# 智能产线监控系统 Smart Production Line SCADA v2.0

## 项目概述

一套完整的**工业物联网（IIoT）解决方案**，覆盖"嵌入式下位机 → PLC → 上位机 SCADA → Web 远程监控"四个层级，使用 **Modbus TCP** 协议实现全链路工业通信。

### 应用场景

模拟智能产线：三温区温度采集、湿度监测、传送带电机控制、产品计数、急停安全保护、上下限报警联动。

---

## 系统架构

```
┌──────────────────────────────────────────────────────┐
│              Web 远程监控面板 (SSE 实时推送)            │
│        WebDashboard/index.html + Canvas 趋势图         │
└──────────────────────┬───────────────────────────────┘
                       │ HTTP SSE :8080
┌──────────────────────┴───────────────────────────────┐
│           PLC 模拟器 (Modbus TCP Server + HTTP API)    │
│    自研 Modbus 协议栈 · 传感器物理仿真 · 100ms 扫描     │
└──────┬───────────────────────┬───────────────────────┘
       │ Modbus TCP :502       │ (参考实现)
┌──────┴───────────────┐  ┌────┴───────────────────────┐
│  SCADA 上位机         │  │  STM32 嵌入式固件           │
│  WinForms 深色UI      │  │  FreeRTOS + LWIP + ADC     │
│  趋势图 · 报警 · 控制  │  │  急停冗余 · 安全监控        │
└──────────────────────┘  └────────────────────────────┘
```

---

## Modbus TCP 地址映射表

### Coils（数字量输出）

| 地址 | 功能 | OFF | ON |
|------|------|-----|----|
| 0 | 传送带电机 | 停止 | 运行 |
| 1 | 绿色指示灯 | 熄灭 | 点亮 |
| 2 | 红色报警灯 | 熄灭 | 点亮 |
| 3 | 蜂鸣器 | 静音 | 鸣响 |
| 4 | 冷却风扇 | 停止 | 运行 |
| 5 | 加热器 | 停止 | 加热 |
| 6 | 急停继电器 | 正常 | 急停 |

### Input Registers（模拟量输入）

| 地址 | 参数 | 单位 | 示例 |
|------|------|------|------|
| 0 | 温度区1 | °C×10 | 253→25.3°C |
| 1 | 温度区2 | °C×10 | 279→27.9°C |
| 2 | 温度区3 | °C×10 | 215→21.5°C |
| 3 | 湿度 | %RH×10 | 552→55.2% |
| 4 | 电机电流 | A×10 | 35→3.5A |
| 5 | 电机转速 | RPM | 0~3000 |
| 6 | 当日产量 | 件 | 0~65535 |

### Holding Registers（设定值）

| 地址 | 参数 | 默认值 |
|------|------|--------|
| 10 | 温度高报警限 | 600 (60.0°C) |
| 11 | 温度低报警限 | 50 (5.0°C) |
| 12 | 湿度高报警限 | 800 (80.0%) |
| 13 | 湿度低报警限 | 200 (20.0%) |
| 14 | 电机转速设定 | 1500 RPM |
| 15 | 每小时产量目标 | 500 件 |

---

## 项目结构

```
SmartProductionLine/
├── SmartProductionLine.sln              # VS 解决方案
├── PLC_Simulator/                       # [C#] PLC 模拟器 (可运行)
│   ├── Program.cs                       #   主入口 + 100ms 主循环
│   ├── ModbusTcpServer.cs               #   自研 Modbus TCP 协议栈
│   ├── ModbusDataStore.cs               #   线程安全数据映像
│   ├── SensorSimulator.cs               #   传感器物理仿真
│   └── HttpApiServer.cs                 #   HTTP API + SSE 推送
├── SCADA_Host/                          # [C#] SCADA 上位机 (可运行)
│   ├── MainForm.cs                      #   主界面逻辑
│   ├── MainForm.Designer.cs             #   深色工业风格 UI
│   └── ModbusClient.cs                  #   轻量 Modbus TCP 客户端
├── STM32_Firmware/Core/                 # [C] 嵌入式固件
│   ├── main.c                           #   FreeRTOS 多任务入口
│   ├── modbus_tcp.c / modbus_tcp.h      #   Modbus TCP Server (LWIP)
│   ├── sensor.c / sensor.h              #   ADC + 编码器 + 滤波
│   ├── io_control.c / io_control.h      #   继电器 + 安全监控
│   └── FreeRTOSConfig.h                 #   内核配置
├── WebDashboard/                        # [HTML/JS] Web 监控
│   ├── index.html                       #   主页面
│   ├── css/style.css                    #   深色主题
│   └── js/dashboard.js                  #   SSE 实时 + Canvas 图表
└── 项目文档.html                         # 完整项目文档 (打印PDF)
```

---

## 快速启动

### 直接运行

```bash
# 1. 启动 PLC 模拟器
PLC_Simulator/bin/Debug/PLC_Simulator.exe

# 2. 启动 SCADA 上位机 → 点击"连接"
SCADA_Host/bin/Debug/SCADA_Host.exe

# 3. 浏览器打开 Web 监控面板
http://localhost:8080
```

### 编译

```bash
msbuild SmartProductionLine.sln /p:Configuration=Debug
```

**环境要求:** Windows 10/11, .NET Framework 4.8

---

## 技术特点

- **零外部依赖** — 全项目不使用任何 NuGet 包，纯 .NET Framework 标准库
- **自研 Modbus 协议栈** — 从 Socket 层完整实现 FC01~FC16，符合 RFC 标准
- **SSE 实时推送** — 序列号心跳机制，断开 1.5 秒即感知，不依赖 TCP 状态
- **传感器物理仿真** — 温度漂移+传导热+风扇降温+加热除湿耦合模型
- **三层监控** — 嵌入式本地 / SCADA 上位机 / Web 远程，共享同一 Modbus 地址空间
- **工业安全** — 看门狗复位检测、急停硬件冗余、安全任务独立优先级
- **线程安全** — ReaderWriterLockSlim 保护数据映像，多客户端并发读写安全

## 接入真实 PLC

将 SCADA_Host 的 IP 地址改为真实 PLC IP，确认寄存器分配与地址映射表一致即可。

## License

MIT
