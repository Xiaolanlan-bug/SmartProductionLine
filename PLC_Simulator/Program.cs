using System;
using System.IO;
using System.Threading;

namespace PLC_Simulator
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.Title = "智能产线 PLC 模拟器 | Modbus:502 | HTTP:8080";
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔══════════════════════════════════════════╗");
            Console.WriteLine("║   智能产线 PLC 模拟器 v1.0               ║");
            Console.WriteLine("║   Modbus TCP :502  |  HTTP API :8080     ║");
            Console.WriteLine("╚══════════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine();

            var store = new ModbusDataStore();
            var sensor = new SensorSimulator(store);

            // 初始化默认设定值
            store.WriteHoldingRegister(10, 600);
            store.WriteHoldingRegister(11, 50);
            store.WriteHoldingRegister(12, 800);
            store.WriteHoldingRegister(13, 200);
            store.WriteHoldingRegister(14, 1500);
            store.WriteHoldingRegister(15, 500);

            // 启动 Modbus TCP Server
            var server = new ModbusTcpServer(store, 502);
            server.Start();

            // 启动 HTTP API Server (为 WebDashboard 提供桥梁)
            string webRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\..\\WebDashboard");
            var http = new HttpApiServer(store, 8080, webRoot);
            http.Start();

            // 主循环：模拟 PLC 扫描周期
            Console.WriteLine("[PLC] 进入运行模式 (RUN)...");
            Console.WriteLine("[PLC] 浏览器打开 http://127.0.0.1:8080 查看 Web 面板\n");

            long scanCount = 0;
            while (server.IsRunning)
            {
                scanCount++;
                bool conveyorRunning = store.ReadCoil(0);
                bool emergencyStop = store.ReadDiscreteInput(0);
                bool motorOverload = store.ReadDiscreteInput(3);

                // 急停时强制关断传送带
                if (emergencyStop && conveyorRunning)
                {
                    store.WriteCoil(0, false);
                    Console.WriteLine("[PLC] ⚠ 急停触发 —— 传送带已强制停止！");
                }

                // 更新传感器模拟值
                sensor.Update(store.ReadCoil(0), emergencyStop, motorOverload);

                // SSE 推送 (每 2 个周期 = 200ms，避免页面刷新过快)
                if (scanCount % 2 == 0)
                    http.BroadcastToSse();

                // 每 50 个周期打印一次状态
                if (scanCount % 50 == 0)
                {
                    var t1 = store.ReadInputRegister(0) / 10.0;
                    var t2 = store.ReadInputRegister(1) / 10.0;
                    var h  = store.ReadInputRegister(3) / 10.0;
                    var spd= store.ReadInputRegister(5);
                    var cnt= store.ReadInputRegister(6);
                    Console.WriteLine($"[SCAN #{scanCount:D4}] T1={t1:F1}°C  T2={t2:F1}°C  RH={h:F1}%  " +
                                      $"转速={spd}RPM  产量={cnt}  传送带={(conveyorRunning?"运行":"停止")}");
                }

                Thread.Sleep(100); // 100ms 扫描周期
            }

            Console.WriteLine("\n[PLC] 模拟器已停止。");
        }
    }
}
