using System;
using System.Threading;

namespace PLC_Simulator
{
    /// <summary>
    /// 传感器模拟器 —— 用数学模型模拟真实工业传感器的输出值
    /// 温湿度带缓慢漂移 + 随机噪声，产品计数随传送带状态递增
    /// </summary>
    public class SensorSimulator
    {
        private readonly Random _rng = new Random();
        private readonly ModbusDataStore _store;

        // 基线值和噪声幅度
        private double _temp1Base = 25.0;   // 温度区1 基线 °C
        private double _temp2Base = 28.0;   // 温度区2
        private double _temp3Base = 22.0;   // 温度区3
        private double _humidityBase = 55.0; // 湿度基线 %RH
        private double _motorCurrentBase = 2.5; // 电机电流 A
        private int    _motorSpeed = 0;      // 当前转速 RPM
        private int    _motorSpeedSetpoint = 1500; // 转速设定值
        private int    _productCount = 0;
        private double _productPhase;        // 用于检测传感器三角波相位

        public SensorSimulator(ModbusDataStore store)
        {
            _store = store;
        }

        /// <summary>每个 PLC 扫描周期调用一次，更新所有输入寄存器和离散输入</summary>
        public void Update(bool conveyorRunning, bool emergencyStop, bool motorOverload)
        {
            // ── 温度（缓慢漂移 + 噪声）──
            _temp1Base += (_rng.NextDouble() - 0.5) * 0.08;
            _temp2Base += (_rng.NextDouble() - 0.5) * 0.10;
            _temp3Base += (_rng.NextDouble() - 0.5) * 0.06;
            // 如果传送带运行，电机发热会传导到温区1
            if (conveyorRunning) _temp1Base += 0.03;
            // 风扇开启时温度下降
            if (_store.ReadCoil(4)) { _temp1Base -= 0.05; _temp2Base -= 0.04; }
            // 加热器开启时温度上升
            if (_store.ReadCoil(5)) { _temp3Base += 0.12; }

            _temp1Base = Clamp(_temp1Base, -10, 80);
            _temp2Base = Clamp(_temp2Base, -10, 80);
            _temp3Base = Clamp(_temp3Base, -10, 80);

            // ── 湿度 ──
            _humidityBase += (_rng.NextDouble() - 0.5) * 0.20;
            if (_store.ReadCoil(5)) _humidityBase -= 0.15; // 加热除湿
            _humidityBase = Clamp(_humidityBase, 10, 95);

            // ── 电机转速 ──
            _motorSpeedSetpoint = _store.ReadHoldingRegister(14);
            if (_motorSpeedSetpoint < 0) _motorSpeedSetpoint = 0;
            if (_motorSpeedSetpoint > 3000) _motorSpeedSetpoint = 3000;

            if (conveyorRunning && !emergencyStop && !motorOverload)
            {
                // 转速向设定值平滑逼近
                _motorSpeed += (int)((_motorSpeedSetpoint - _motorSpeed) * 0.3);
                _motorSpeed += _rng.Next(-15, 16);
            }
            else
            {
                // 停机减速
                _motorSpeed -= _rng.Next(1, 40);
            }
            _motorSpeed = Clamp(_motorSpeed, 0, 3000);

            // 电机电流：正比于转速 + 负载波动
            double currentBase = conveyorRunning ? (2.0 + _motorSpeed / 1500.0 * 3.0) : 0.05;
            currentBase += (_rng.NextDouble() - 0.5) * 0.30;
            _motorCurrentBase = Clamp(currentBase, 0, 12);

            // ── 产品计数 ──
            if (conveyorRunning && !emergencyStop)
            {
                // 用三角波模拟物体经过光电传感器的时刻
                _productPhase += 0.04 + (_motorSpeed / 1500.0) * 0.06;
                if (_productPhase > 1.0)
                {
                    _productPhase -= 1.0;
                    _productCount++;
                }
            }

            // ── 写入 Input Registers ──
            _store.WriteInputRegister(0, (ushort)(_temp1Base * 10));       // 温度1 (x10)
            _store.WriteInputRegister(1, (ushort)(_temp2Base * 10));       // 温度2 (x10)
            _store.WriteInputRegister(2, (ushort)(_temp3Base * 10));       // 温度3 (x10)
            _store.WriteInputRegister(3, (ushort)(_humidityBase * 10));    // 湿度 (x10)
            _store.WriteInputRegister(4, (ushort)(_motorCurrentBase * 10));// 电机电流 (x10)
            _store.WriteInputRegister(5, (ushort)_motorSpeed);             // 转速 RPM
            _store.WriteInputRegister(6, (ushort)(_productCount % 65536)); // 当日产量

            // ── 写入 Discrete Inputs ──
            _store.WriteDiscreteInput(0, emergencyStop);          // 急停按钮状态
            _store.WriteDiscreteInput(1, _productPhase > 0.85);   // 接近传感器（产品到位）
            _store.WriteDiscreteInput(2, conveyorRunning && _motorSpeed > 100); // 传送带运行反馈
            _store.WriteDiscreteInput(3, motorOverload);          // 电机过载
        }

        private static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}
