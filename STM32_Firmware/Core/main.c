/**
 * main.c —— 智能产线下位机主程序
 * 芯片: STM32F407VETx  平台: ARM Cortex-M4  系统: FreeRTOS
 * 功能: Modbus TCP Server + 传感器采集 + 执行器控制
 */

#include "FreeRTOS.h"
#include "task.h"
#include "semphr.h"
#include "modbus_tcp.h"
#include "sensor.h"
#include "io_control.h"

/* ── 任务句柄 ── */
static TaskHandle_t xModbusTask     = NULL;
static TaskHandle_t xSensorTask     = NULL;
static TaskHandle_t xIOCtrlTask     = NULL;
static TaskHandle_t xSafetyTask     = NULL;

/* ── 全局数据存储 (Modbus 寄存器/线圈映像) ── */
extern ModbusDataStore_t g_modbus_store;

/* ── 看门狗 ── */
#define WDG_TIMEOUT_MS  1000

/* ─────────────────────────────────────────────
 * 入口
 * ───────────────────────────────────────────── */
int main(void)
{
    /* 硬件初始化 */
    HAL_Init();
    SystemClock_Config();
    MX_GPIO_Init();        /* IO: 继电器输出 + 数字量输入 */
    MX_ADC1_Init();        /* ADC: 温度/湿度/电流模拟量采集 */
    MX_USART3_UART_Init(); /* 调试串口 */

    /* 看门狗 */
    IWDG_Init(WDG_TIMEOUT_MS);

    /* Modbus 数据存储初始化 */
    ModbusStore_Init(&g_modbus_store);

    /* 加载默认参数 (Holding Registers) */
    g_modbus_store.holding[10] = 600;   /* 温度高报 60.0°C */
    g_modbus_store.holding[11] = 50;    /* 温度低报 5.0°C */
    g_modbus_store.holding[12] = 800;   /* 湿度高报 80.0% */
    g_modbus_store.holding[13] = 200;   /* 湿度低报 20.0% */
    g_modbus_store.holding[14] = 1500;  /* 默认转速 RPM */
    g_modbus_store.holding[15] = 500;   /* 产量目标 */

    /* ── 创建 FreeRTOS 任务 ── */
    xTaskCreate(vModbusServerTask, "Modbus",  1024, NULL, 4, &xModbusTask);
    xTaskCreate(vSensorAcqTask,     "Sensor",  512, NULL, 3, &xSensorTask);
    xTaskCreate(vIOCtrlTask,        "IOCtrl",  256, NULL, 2, &xIOCtrlTask);
    xTaskCreate(vSafetyMonitorTask, "Safety",  256, NULL, 5, &xSafetyTask);

    /* 启动调度器 */
    vTaskStartScheduler();

    while (1) { /* 不应到达 */ }
}

/* ─────────────────────────────────────────────
 * 看门狗复位检测
 * ───────────────────────────────────────────── */
void HAL_MspInit(void)
{
    __HAL_RCC_SYSCFG_CLK_ENABLE();
    if (__HAL_RCC_GET_FLAG(RCC_FLAG_IWDGRSTF))
    {
        /* 上电时检测到看门狗复位 —— 安全态：关闭所有输出 */
        EmergencyStop();
        __HAL_RCC_CLEAR_RESET_FLAGS();
    }
}
