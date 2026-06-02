/**
 * sensor.c —— 传感器采集实现
 *
 * 采集频率: 100ms (由 vSensorAcqTask 控制)
 * 滤波算法: 滑动平均 (窗口 10)
 * 存储: 直接写入 g_modbus_store.input_registers[]
 */
#include "sensor.h"
#include "modbus_tcp.h"
#include "FreeRTOS.h"
#include "task.h"

extern ModbusDataStore_t g_modbus_store;

/* ── 滑动平均缓冲 ── */
#define FILT_WIN 10
static uint16_t _filt_temp1[FILT_WIN] = {0};
static uint16_t _filt_temp2[FILT_WIN] = {0};
static uint16_t _filt_temp3[FILT_WIN] = {0};
static uint16_t _filt_hum[FILT_WIN]   = {0};
static uint16_t _filt_cur[FILT_WIN]   = {0};
static uint8_t  _filt_idx = 0;

/* 产品计数 */
static volatile uint32_t _product_count = 0;

/* 编码器脉冲累计 */
static volatile uint32_t _encoder_pulses = 0;

/* ─────────────────────────────────────────────
 * 硬件初始化
 * ───────────────────────────────────────────── */
void Sensor_Init(void)
{
    /* ADC + DMA 已在 main.c MX_ADC1_Init() 中配置 */
    /* 编码器 TIM 在 MX_TIM2_Init() 中配置为 Encoder Mode */
    /* 光电传感器 EXTI 在 MX_GPIO_Init() 中配置 */
}

/* ─────────────────────────────────────────────
 * 滑动平均滤波
 * ───────────────────────────────────────────── */
static uint16_t MovingAvg(uint16_t *buf, uint16_t new_val)
{
    buf[_filt_idx] = new_val;
    uint32_t sum = 0;
    for (int i = 0; i < FILT_WIN; i++)
        sum += buf[i];
    return (uint16_t)(sum / FILT_WIN);
}

/* ─────────────────────────────────────────────
 * FreeRTOS 传感器采集任务
 * ───────────────────────────────────────────── */
void vSensorAcqTask(void *pvParameters)
{
    (void)pvParameters;

    ADC_HandleTypeDef hadc1;
    uint16_t adc_buf[5];

    while (1)
    {
        /* ── ADC 采集(5通道) ── */
        HAL_ADC_Start_DMA(&hadc1, (uint32_t *)adc_buf, 5);

        /* 等待 DMA 完成 (或使用信号量) */
        ulTaskNotifyTake(pdTRUE, pdMS_TO_TICKS(50));

        /* 滑动平均 + 写入 Modbus 映像 */
        uint16_t t1 = MovingAvg(_filt_temp1, adc_buf[0]);
        uint16_t t2 = MovingAvg(_filt_temp2, adc_buf[1]);
        uint16_t t3 = MovingAvg(_filt_temp3, adc_buf[2]);
        uint16_t hm = MovingAvg(_filt_hum,   adc_buf[3]);
        uint16_t cu = MovingAvg(_filt_cur,   adc_buf[4]);

        g_modbus_store.input_registers[0] = t1;
        g_modbus_store.input_registers[1] = t2;
        g_modbus_store.input_registers[2] = t3;
        g_modbus_store.input_registers[3] = hm;
        g_modbus_store.input_registers[4] = cu;

        /* ── 转速计算 ── */
        uint32_t pulses = _encoder_pulses;
        _encoder_pulses = 0;
        uint16_t rpm = (uint16_t)((pulses * 60000UL) / (ENCODER_PPR * SPEED_SAMPLE_MS));
        g_modbus_store.input_registers[5] = rpm;

        /* ── 产品计数 ── */
        g_modbus_store.input_registers[6] = (uint16_t)(_product_count & 0xFFFF);

        /* ── 离散输入状态 ── */
        g_modbus_store.discrete_inputs[0] = HAL_GPIO_ReadPin(GPIOB, GPIO_PIN_0); /* 急停 */
        g_modbus_store.discrete_inputs[1] = HAL_GPIO_ReadPin(GPIOB, GPIO_PIN_1); /* 接近传感器 */
        g_modbus_store.discrete_inputs[3] = HAL_GPIO_ReadPin(GPIOB, GPIO_PIN_3); /* 过载 */

        _filt_idx = (_filt_idx + 1) % FILT_WIN;
        vTaskDelay(pdMS_TO_TICKS(100));
    }
}

/* ─────────────────────────────────────────────
 * 光电传感器中断 —— 产品计数
 * ───────────────────────────────────────────── */
void HAL_GPIO_EXTI_Callback(uint16_t GPIO_Pin)
{
    if (GPIO_Pin == GPIO_PIN_1) {
        _product_count++;
    }
    if (GPIO_Pin == GPIO_PIN_0) {
        /* 急停按钮触发 —— 由 SafetyTask 处理 */
    }
}

/* 编码器 TIM 溢出中断 */
void HAL_TIM_IC_CaptureCallback(TIM_HandleTypeDef *htim)
{
    if (htim->Instance == TIM2) {
        _encoder_pulses++;
    }
}
