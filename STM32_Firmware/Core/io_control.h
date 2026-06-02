/**
 * io_control.h —— 执行器 IO 控制模块
 *
 * 继电器输出映射 (PA4-PA9, PB12-PB15):
 *   PA4 = 传送带电机接触器
 *   PA5 = 绿色运行灯
 *   PA6 = 红色报警灯
 *   PA7 = 蜂鸣器
 *   PA8 = 冷却风扇
 *   PA9 = 加热器 SSR
 *   PB12 = 急停继电器
 */
#ifndef __IO_CONTROL_H
#define __IO_CONTROL_H

#include <stdbool.h>

void IO_Init(void);
void vIOCtrlTask(void *pvParameters);
void vSafetyMonitorTask(void *pvParameters);
void EmergencyStop(void);

#endif /* __IO_CONTROL_H */
