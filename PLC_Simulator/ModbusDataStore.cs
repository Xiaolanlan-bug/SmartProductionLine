using System;
using System.Collections.Concurrent;
using System.Threading;

namespace PLC_Simulator
{
    /// <summary>
    /// Modbus 数据存储 —— 线圈 / 离散输入 / 保持寄存器 / 输入寄存器
    /// 模拟一台 PLC 的内存映像
    /// </summary>
    public class ModbusDataStore
    {
        // 线圈 (Coils) —— 数字量输出，可读可写，地址 0..199
        private readonly bool[] _coils = new bool[200];
        // 离散输入 (Discrete Inputs) —— 数字量输入，只读，地址 0..199
        private readonly bool[] _discreteInputs = new bool[200];
        // 保持寄存器 (Holding Registers) —— 模拟量/设置值，可读可写，地址 0..199
        private readonly ushort[] _holdingRegisters = new ushort[200];
        // 输入寄存器 (Input Registers) —— 模拟量输入，只读，地址 0..199
        private readonly ushort[] _inputRegisters = new ushort[200];

        private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();

        // ── Coils ────────────────────────────────────────────
        public bool ReadCoil(int addr)
        {
            _lock.EnterReadLock();
            try { return _coils[addr]; }
            finally { _lock.ExitReadLock(); }
        }

        public void WriteCoil(int addr, bool value)
        {
            _lock.EnterWriteLock();
            try { _coils[addr] = value; }
            finally { _lock.ExitWriteLock(); }
        }

        public bool[] ReadCoils(int addr, int count)
        {
            _lock.EnterReadLock();
            try
            {
                var result = new bool[count];
                Array.Copy(_coils, addr, result, 0, count);
                return result;
            }
            finally { _lock.ExitReadLock(); }
        }

        public void WriteCoils(int addr, bool[] values)
        {
            _lock.EnterWriteLock();
            try { Array.Copy(values, 0, _coils, addr, values.Length); }
            finally { _lock.ExitWriteLock(); }
        }

        // ── Discrete Inputs ──────────────────────────────────
        public bool ReadDiscreteInput(int addr)
        {
            _lock.EnterReadLock();
            try { return _discreteInputs[addr]; }
            finally { _lock.ExitReadLock(); }
        }

        public bool[] ReadDiscreteInputs(int addr, int count)
        {
            _lock.EnterReadLock();
            try
            {
                var result = new bool[count];
                Array.Copy(_discreteInputs, addr, result, 0, count);
                return result;
            }
            finally { _lock.ExitReadLock(); }
        }

        public void WriteDiscreteInput(int addr, bool value)
        {
            _lock.EnterWriteLock();
            try { _discreteInputs[addr] = value; }
            finally { _lock.ExitWriteLock(); }
        }

        // ── Input Registers ──────────────────────────────────
        public ushort ReadInputRegister(int addr)
        {
            _lock.EnterReadLock();
            try { return _inputRegisters[addr]; }
            finally { _lock.ExitReadLock(); }
        }

        public ushort[] ReadInputRegisters(int addr, int count)
        {
            _lock.EnterReadLock();
            try
            {
                var result = new ushort[count];
                Array.Copy(_inputRegisters, addr, result, 0, count);
                return result;
            }
            finally { _lock.ExitReadLock(); }
        }

        public void WriteInputRegister(int addr, ushort value)
        {
            _lock.EnterWriteLock();
            try { _inputRegisters[addr] = value; }
            finally { _lock.ExitWriteLock(); }
        }

        // ── Holding Registers ────────────────────────────────
        public ushort ReadHoldingRegister(int addr)
        {
            _lock.EnterReadLock();
            try { return _holdingRegisters[addr]; }
            finally { _lock.ExitReadLock(); }
        }

        public ushort[] ReadHoldingRegisters(int addr, int count)
        {
            _lock.EnterReadLock();
            try
            {
                var result = new ushort[count];
                Array.Copy(_holdingRegisters, addr, result, 0, count);
                return result;
            }
            finally { _lock.ExitReadLock(); }
        }

        public void WriteHoldingRegister(int addr, ushort value)
        {
            _lock.EnterWriteLock();
            try { _holdingRegisters[addr] = value; }
            finally { _lock.ExitWriteLock(); }
        }

        public void WriteHoldingRegisters(int addr, ushort[] values)
        {
            _lock.EnterWriteLock();
            try { Array.Copy(values, 0, _holdingRegisters, addr, values.Length); }
            finally { _lock.ExitWriteLock(); }
        }
    }
}
