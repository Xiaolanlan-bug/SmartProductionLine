/**
 * io_control.c —— 执行器控制 + 安全监控实现
 *
 * 控制策略:
 *   1. 安全优先: 急停信号直接硬件切断（继电器冗余）
 *   2. vIOCtrlTask 按 coils[] 刷新 IO 输出
 *   3. vSafetyMonitorTask 独立监控，超限时自动停机
 */
#include "io_control.h"
#include "modbus_tcp.h"
#include "FreeRTOS.h"
#include "task.h"
#include "stm32f4xx_hal.h"

extern ModbusDataStore_t g_modbus_store;

/* ── IO 引脚列表 ── */
static const uint16_t _output_pins[] = {
    GPIO_PIN_4,  /* PA4: 传送带 */
    GPIO_PIN_5,  /* PA5: 绿灯 */
    GPIO_PIN_6,  /* PA6: 红灯 */
    GPIO_PIN_7,  /* PA7: 蜂鸣器 */
    GPIO_PIN_8,  /* PA8: 风扇 */
    GPIO_PIN_9,  /* PA9: 加热器 */
    GPIO_PIN_12  /* PB12: 急停继电器 */
};
static GPIO_TypeDef *const _output_ports[] = {
    GPIOA, GPIOA, GPIOA, GPIOA, GPIOA, GPIOA, GPIOB
};

void IO_Init(void)
{
    /* GPIO 已在 MX_GPIO_Init 中配置为推挽输出 */
    /* 上电默认: 全部输出低电平 (安全态) */
    for (int i = 0; i < 7; i++)
        HAL_GPIO_WritePin(_output_ports[i], _output_pins[i], GPIO_PIN_RESET);
}

/* ─────────────────────────────────────────────
 * IO 控制任务 —— 同步 coils[] 到物理输出
 * 周期: 50ms
 * ───────────────────────────────────────────── */
void vIOCtrlTask(void *pvParameters)
{
    (void)pvParameters;
    IO_Init();

    bool prev_estop = false;
    while (1)
    {
        /* 急停上升沿 → 强制复位所有执行器 */
        bool now_estop = g_modbus_store.coils[6];
        if (now_estop && !prev_estop) {
            EmergencyStop();
        }
        prev_estop = now_estop;

        /* 急停有效期间，忽略所有控制信号 */
        if (now_estop) {
            for (int i = 0; i < 6; i++)
                HAL_GPIO_WritePin(_output_ports[i], _output_pins[i], GPIO_PIN_RESET);
            HAL_GPIO_WritePin(_output_ports[6], _output_pins[6], GPIO_PIN_SET); /* 急停继电器吸合 */
        } else {
            /* 正常模式: 逐个刷新 */
            for (int i = 0; i < 7; i++) {
                GPIO_PinState state = g_modbus_store.coils[i]
                                    ? GPIO_PIN_SET : GPIO_PIN_RESET;
                HAL_GPIO_WritePin(_output_ports[i], _output_pins[i], state);
            }
        }

        /* 传送带运行反馈 */
        g_modbus_store.discrete_inputs[2] =
            (g_modbus_store.coils[0] && !now_estop);

        vTaskDelay(pdMS_TO_TICKS(50));
    }
}

/* ─────────────────────────────────────────────
 * 安全监控任务 —— 超限自动保护
 * 周期: 200ms
 * ───────────────────────────────────────────── */
void vSafetyMonitorTask(void *pvParameters)
{
    (void)pvParameters;

    while (1)
    {
        /* 温度1 超高限 */
        uint16_t t1 = g_modbus_store.input_registers[0];
        uint16_t t_hi = g_modbus_store.holding_registers[10];
        uint16_t t_lo = g_modbus_store.holding_registers[11];

        if (t1 > t_hi || t1 < t_lo)
        {
            g_modbus_store.coils[2] = true;  /* 亮红灯 */
            g_modbus_store.coils[3] = true;  /* 蜂鸣器 */
            /* 严重超限自动停传送带 */
            if (t1 > t_hi + 100) {
                g_modbus_store.coils[0] = false;
            }
        }
        else
        {
            g_modbus_store.coils[2] = false;
            g_modbus_store.coils[3] = false;
        }

        /* 电机过载保护 */
        uint16_t cur = g_modbus_store.input_registers[4];
        if (cur > 100) /* >10.0A */
        {
            g_modbus_store.discrete_inputs[3] = true;
            g_modbus_store.coils[0] = false;   /* 停传送带 */
        }
        else
        {
            g_modbus_store.discrete_inputs[3] = false;
        }

        vTaskDelay(pdMS_TO_TICKS(200));
    }
}

/* ─────────────────────────────────────────────
 * 紧急停机 —— 硬件级别安全操作
 * ───────────────────────────────────────────── */
void EmergencyStop(void)
{
    /* 关闭所有执行器输出 */
    for (int i = 0; i < 6; i++)
        HAL_GPIO_WritePin(_output_ports[i], _output_pins[i], GPIO_PIN_RESET);

    /* 吸合急停继电器 (常闭触点断开，硬件切断动力电源) */
    HAL_GPIO_WritePin(GPIOB, GPIO_PIN_12, GPIO_PIN_SET);

    /* 更新 Modbus 映像 */
    for (int i = 0; i < 6; i++)
        g_modbus_store.coils[i] = false;
    g_modbus_store.coils[6] = true;

    /* 红灯+蜂鸣器报警 */
    g_modbus_store.coils[2] = true;
    g_modbus_store.coils[3] = true;
}
