using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace PLC_Simulator
{
    /// <summary>
    /// 轻量级 Modbus TCP Server（RFC 标准实现）
    /// 支持 FC 01/02/03/04/05/06/15/16
    /// </summary>
    public class ModbusTcpServer : IDisposable
    {
        private readonly ModbusDataStore _store;
        private TcpListener _listener;
        private Thread _listenThread;
        private volatile bool _running;
        private readonly int _port;

        public bool IsRunning => _running;

        public ModbusTcpServer(ModbusDataStore store, int port = 502)
        {
            _store = store;
            _port = port;
        }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Any, _port);
            _listener.Start();
            _running = true;
            _listenThread = new Thread(ListenLoop) { IsBackground = true, Name = "ModbusTCP-Listener" };
            _listenThread.Start();
            Console.WriteLine($"[ModbusTCP Server] 监听端口 {_port} ...");
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listenThread?.Join(3000);
        }

        private void ListenLoop()
        {
            while (_running)
            {
                try
                {
                    var client = _listener.AcceptTcpClient();
                    var t = new Thread(HandleClient) { IsBackground = true };
                    t.Start(client);
                }
                catch (SocketException) { /* 关闭时正常抛异常 */ }
                catch (ObjectDisposedException) { }
            }
        }

        private void HandleClient(object obj)
        {
            using (var tcp = (TcpClient)obj)
            using (var stream = tcp.GetStream())
            {
                tcp.ReceiveTimeout = 10000;
                tcp.SendTimeout = 10000;
                var ep = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
                Console.WriteLine($"[ModbusTCP] 客户端连接: {ep}");

                try
                {
                    while (_running && tcp.Connected)
                    {
                        // ── 读取 MBAP 头 (7 bytes) ──
                        byte[] header = ReadExact(stream, 7);
                        if (header == null) break;

                        ushort tid = BigEndian(header, 0);   // Transaction ID
                        ushort pid = BigEndian(header, 2);   // Protocol ID (总是0)
                        ushort len = BigEndian(header, 4);    // 后续字节数
                        byte   uid = header[6];               // Unit ID

                        // ── 读取 PDU ──
                        int pduLen = len - 1;  // 减去 UID
                        if (pduLen < 1 || pduLen > 253) break;
                        byte[] pdu = ReadExact(stream, pduLen);
                        if (pdu == null) break;

                        byte fn = pdu[0]; // 功能码
                        byte[] rspPdu = ProcessFunction(fn, pdu);

                        // ── 构造响应 ──
                        byte[] rspHeader = new byte[7];
                        WriteBigEndian(rspHeader, 0, tid);
                        WriteBigEndian(rspHeader, 2, 0);
                        int rspLen = 1 + rspPdu.Length;
                        WriteBigEndian(rspHeader, 4, (ushort)rspLen);
                        rspHeader[6] = uid;

                        stream.Write(rspHeader, 0, 7);
                        stream.Write(rspPdu, 0, rspPdu.Length);
                        stream.Flush();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ModbusTCP] 会话异常 ({ep}): {ex.Message}");
                }
                finally
                {
                    Console.WriteLine($"[ModbusTCP] 客户端断开: {ep}");
                }
            }
        }

        // ══════════════════════════════════════════════════════
        //  Modbus 功能码处理
        // ══════════════════════════════════════════════════════
        private byte[] ProcessFunction(byte fn, byte[] pdu)
        {
            try
            {
                switch (fn)
                {
                    case 0x01: return HandleReadCoils(pdu);
                    case 0x02: return HandleReadDiscreteInputs(pdu);
                    case 0x03: return HandleReadHoldingRegisters(pdu);
                    case 0x04: return HandleReadInputRegisters(pdu);
                    case 0x05: return HandleWriteSingleCoil(pdu);
                    case 0x06: return HandleWriteSingleRegister(pdu);
                    case 0x0F: return HandleWriteMultipleCoils(pdu);
                    case 0x10: return HandleWriteMultipleRegisters(pdu);
                    default:   return ErrorResponse(fn, 0x01); // 非法功能码
                }
            }
            catch (Exception)
            {
                return ErrorResponse(fn, 0x04); // 从设备故障
            }
        }

        private byte[] HandleReadCoils(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            if (count < 1 || count > 2000) return ErrorResponse(0x01, 0x03);
            bool[] vals = _store.ReadCoils(addr, count);
            int byteCount = (count + 7) / 8;
            byte[] rsp = new byte[2 + byteCount];
            rsp[0] = 0x01;
            rsp[1] = (byte)byteCount;
            for (int i = 0; i < count; i++)
                if (vals[i]) rsp[2 + i / 8] |= (byte)(1 << (i % 8));
            return rsp;
        }

        private byte[] HandleReadDiscreteInputs(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            if (count < 1 || count > 2000) return ErrorResponse(0x02, 0x03);
            bool[] vals = _store.ReadDiscreteInputs(addr, count);
            int byteCount = (count + 7) / 8;
            byte[] rsp = new byte[2 + byteCount];
            rsp[0] = 0x02;
            rsp[1] = (byte)byteCount;
            for (int i = 0; i < count; i++)
                if (vals[i]) rsp[2 + i / 8] |= (byte)(1 << (i % 8));
            return rsp;
        }

        private byte[] HandleReadInputRegisters(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            if (count < 1 || count > 125) return ErrorResponse(0x04, 0x03);
            ushort[] vals = _store.ReadInputRegisters(addr, count);
            byte[] rsp = new byte[2 + count * 2];
            rsp[0] = 0x04;
            rsp[1] = (byte)(count * 2);
            for (int i = 0; i < count; i++)
                WriteBigEndian(rsp, 2 + i * 2, vals[i]);
            return rsp;
        }

        private byte[] HandleReadHoldingRegisters(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            if (count < 1 || count > 125) return ErrorResponse(0x03, 0x03);
            ushort[] vals = _store.ReadHoldingRegisters(addr, count);
            byte[] rsp = new byte[2 + count * 2];
            rsp[0] = 0x03;
            rsp[1] = (byte)(count * 2);
            for (int i = 0; i < count; i++)
                WriteBigEndian(rsp, 2 + i * 2, vals[i]);
            return rsp;
        }

        private byte[] HandleWriteSingleCoil(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            bool val = BigEndian(pdu, 3) == 0xFF00;
            _store.WriteCoil(addr, val);
            byte[] rsp = new byte[5];
            rsp[0] = 0x05;
            WriteBigEndian(rsp, 1, (ushort)addr);
            WriteBigEndian(rsp, 3, val ? (ushort)0xFF00 : (ushort)0x0000);
            return rsp;
        }

        private byte[] HandleWriteSingleRegister(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            ushort val = BigEndian(pdu, 3);
            _store.WriteHoldingRegister(addr, val);
            byte[] rsp = new byte[5];
            rsp[0] = 0x06;
            WriteBigEndian(rsp, 1, (ushort)addr);
            WriteBigEndian(rsp, 3, val);
            return rsp;
        }

        private byte[] HandleWriteMultipleCoils(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            int byteCount = pdu[5];
            if (count < 1 || count > 1968) return ErrorResponse(0x0F, 0x03);
            bool[] vals = new bool[count];
            for (int i = 0; i < count; i++)
                vals[i] = (pdu[6 + i / 8] & (1 << (i % 8))) != 0;
            _store.WriteCoils(addr, vals);
            byte[] rsp = new byte[5];
            rsp[0] = 0x0F;
            WriteBigEndian(rsp, 1, (ushort)addr);
            WriteBigEndian(rsp, 3, (ushort)count);
            return rsp;
        }

        private byte[] HandleWriteMultipleRegisters(byte[] pdu)
        {
            int addr = BigEndian(pdu, 1);
            int count = BigEndian(pdu, 3);
            int byteCount = pdu[5];
            if (count < 1 || count > 123) return ErrorResponse(0x10, 0x03);
            ushort[] vals = new ushort[count];
            for (int i = 0; i < count; i++)
                vals[i] = BigEndian(pdu, 6 + i * 2);
            _store.WriteHoldingRegisters(addr, vals);
            byte[] rsp = new byte[5];
            rsp[0] = 0x10;
            WriteBigEndian(rsp, 1, (ushort)addr);
            WriteBigEndian(rsp, 3, (ushort)count);
            return rsp;
        }

        private byte[] ErrorResponse(byte fn, byte code)
        {
            return new byte[] { (byte)(fn | 0x80), code };
        }

        // ══════════════════════════════════════════════════════
        //  工具方法
        // ══════════════════════════════════════════════════════
        private static ushort BigEndian(byte[] buf, int offset)
            => (ushort)((buf[offset] << 8) | buf[offset + 1]);

        private static void WriteBigEndian(byte[] buf, int offset, ushort val)
        {
            buf[offset] = (byte)(val >> 8);
            buf[offset + 1] = (byte)(val & 0xFF);
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            var buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n = stream.Read(buf, offset, count - offset);
                if (n <= 0) return null;
                offset += n;
            }
            return buf;
        }

        public void Dispose() => Stop();
    }
}
