using System;
using System.Net.Sockets;

namespace SCADA_Host
{
    /// <summary>
    /// 轻量级 Modbus TCP Client —— 零依赖，纯 Socket 实现
    /// </summary>
    public class ModbusClient : IDisposable
    {
        private TcpClient _tcp;
        private NetworkStream _stream;
        private readonly object _lock = new object();
        private ushort _transactionId;

        public bool Connected => _tcp?.Connected ?? false;

        public void Connect(string ip, int port = 502)
        {
            _tcp = new TcpClient { ReceiveTimeout = 5000, SendTimeout = 5000 };
            _tcp.Connect(ip, port);
            _stream = _tcp.GetStream();
        }

        public void Disconnect()
        {
            _stream?.Close();
            _tcp?.Close();
        }

        private ushort NextTid() { lock (_lock) { _transactionId++; return _transactionId; } }

        // ══════════════════════════════════════════════════════
        //  Coils 操作
        // ══════════════════════════════════════════════════════
        public bool[] ReadCoils(int addr, int count)
            => BitsFromResponse(SendReceive(0x01, addr, count), count);

        public bool ReadCoil(int addr)
            => ReadCoils(addr, 1)[0];

        public void WriteSingleCoil(int addr, bool value)
            => SendReceive(0x05, addr, value ? 0xFF00 : 0x0000);

        public void WriteMultipleCoils(int addr, bool[] values)
            => SendMultiBits(0x0F, addr, values);

        // ══════════════════════════════════════════════════════
        //  Discrete Inputs
        // ══════════════════════════════════════════════════════
        public bool[] ReadDiscreteInputs(int addr, int count)
            => BitsFromResponse(SendReceive(0x02, addr, count), count);

        // ══════════════════════════════════════════════════════
        //  Input Registers
        // ══════════════════════════════════════════════════════
        public ushort[] ReadInputRegisters(int addr, int count)
            => RegistersFromResponse(SendReceive(0x04, addr, count), count);

        // ══════════════════════════════════════════════════════
        //  Holding Registers
        // ══════════════════════════════════════════════════════
        public ushort[] ReadHoldingRegisters(int addr, int count)
            => RegistersFromResponse(SendReceive(0x03, addr, count), count);

        public void WriteSingleRegister(int addr, int value)
            => SendReceive(0x06, addr, value);

        public void WriteMultipleRegisters(int addr, ushort[] values)
        {
            int byteCount = values.Length * 2;
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x10;
            WriteBigEndian(pdu, 1, (ushort)addr);
            WriteBigEndian(pdu, 3, (ushort)values.Length);
            pdu[5] = (byte)byteCount;
            for (int i = 0; i < values.Length; i++)
                WriteBigEndian(pdu, 6 + i * 2, values[i]);
            SendPdu(pdu);
        }

        // ══════════════════════════════════════════════════════
        //  核心收发
        // ══════════════════════════════════════════════════════
        private byte[] SendReceive(byte fn, int addr, int data)
        {
            byte[] pdu = new byte[5];
            pdu[0] = fn;
            WriteBigEndian(pdu, 1, (ushort)addr);
            WriteBigEndian(pdu, 3, (ushort)data);
            return SendPdu(pdu);
        }

        private void SendMultiBits(byte fn, int addr, bool[] values)
        {
            int byteCount = (values.Length + 7) / 8;
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = fn;
            WriteBigEndian(pdu, 1, (ushort)addr);
            WriteBigEndian(pdu, 3, (ushort)values.Length);
            pdu[5] = (byte)byteCount;
            for (int i = 0; i < values.Length; i++)
                if (values[i]) pdu[6 + i / 8] |= (byte)(1 << (i % 8));
            SendPdu(pdu);
        }

        private byte[] SendPdu(byte[] pdu)
        {
            ushort tid = NextTid();
            byte[] frame = new byte[7 + pdu.Length];
            WriteBigEndian(frame, 0, tid);
            // frame[2..3] = 0 (Protocol ID)
            WriteBigEndian(frame, 4, (ushort)(1 + pdu.Length));
            frame[6] = 1; // Unit ID
            Array.Copy(pdu, 0, frame, 7, pdu.Length);

            _stream.Write(frame, 0, frame.Length);
            _stream.Flush();

            // 读响应
            byte[] header = ReadExact(7);
            if (header == null) throw new Exception("Modbus 无响应");
            ushort rspLen = BigEndian(header, 4);
            byte[] rspPdu = ReadExact(rspLen - 1);
            if (rspPdu == null) throw new Exception("Modbus 响应不完整");
            // 检查异常
            if ((rspPdu[0] & 0x80) != 0)
                throw new Exception($"Modbus 异常码: 0x{rspPdu[1]:X2}");
            return rspPdu;
        }

        private bool[] BitsFromResponse(byte[] rsp, int count)
        {
            var bits = new bool[count];
            for (int i = 0; i < count; i++)
                bits[i] = (rsp[2 + i / 8] & (1 << (i % 8))) != 0;
            return bits;
        }

        private ushort[] RegistersFromResponse(byte[] rsp, int count)
        {
            var regs = new ushort[count];
            for (int i = 0; i < count; i++)
                regs[i] = BigEndian(rsp, 2 + i * 2);
            return regs;
        }

        private byte[] ReadExact(int count)
        {
            var buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int n = _stream.Read(buf, offset, count - offset);
                if (n <= 0) return null;
                offset += n;
            }
            return buf;
        }

        private static ushort BigEndian(byte[] buf, int offset)
            => (ushort)((buf[offset] << 8) | buf[offset + 1]);

        private static void WriteBigEndian(byte[] buf, int offset, ushort val)
        {
            buf[offset] = (byte)(val >> 8);
            buf[offset + 1] = (byte)(val & 0xFF);
        }

        public void Dispose() => Disconnect();
    }
}
