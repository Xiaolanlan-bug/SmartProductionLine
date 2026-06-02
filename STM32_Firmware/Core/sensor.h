/**
 * sensor.h —— 传感器采集模块
 * ADC 采集: 温度×3, 湿度, 电机电流
 * 转速: 编码器脉冲计数
 * 产品计数: 光电传感器中断
 */
#ifndef __SENSOR_H
#define __SENSOR_H

#include <stdint.h>

/* ADC 通道定义 */
#define ADC_CH_TEMP1      ADC_CHANNEL_0   /* PA0 */
#define ADC_CH_TEMP2      ADC_CHANNEL_1   /* PA1 */
#define ADC_CH_TEMP3      ADC_CHANNEL_2   /* PA2 */
#define ADC_CH_HUMIDITY   ADC_CHANNEL_3   /* PA3 */
#define ADC_CH_MOTOR_CUR  ADC_CHANNEL_4   /* PA4 */

/* 转速编码器 */
#define ENCODER_PPR       600             /* 每转脉冲数 */
#define SPEED_SAMPLE_MS   500             /* 采样窗口 */

/* ── API ── */
void Sensor_Init(void);
void vSensorAcqTask(void *pvParameters);

/* 标定转换 */
float Temp_ADC2Celsius(uint16_t adc);
float Hum_ADC2Percent(uint16_t adc);
float Cur_ADC2Amps(uint16_t adc);

#endif /* __SENSOR_H */
