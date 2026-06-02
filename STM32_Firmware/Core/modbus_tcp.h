/**
 * modbus_tcp.h —— Modbus TCP Server 协议栈头文件
 * 基于 LWIP RAW API，实现功能码 01/02/03/04/05/06/15/16
 */
#ifndef __MODBUS_TCP_H
#define __MODBUS_TCP_H

#include <stdint.h>
#include <stdbool.h>

/* ── 地址空间上限 ── */
#define COIL_MAX_ADDR           200
#define DISCRETE_INPUT_MAX_ADDR 200
#define INPUT_REG_MAX_ADDR      200
#define HOLDING_REG_MAX_ADDR    200

#define MODBUS_TCP_PORT         502
#define MODBUS_MAX_PDU          253

/* ── Modbus 数据映像 ── */
typedef struct {
    bool    coils[COIL_MAX_ADDR];
    bool    discrete_inputs[DISCRETE_INPUT_MAX_ADDR];
    uint16_t input_registers[INPUT_REG_MAX_ADDR];
    uint16_t holding_registers[HOLDING_REG_MAX_ADDR];
} ModbusDataStore_t;

/* ── 功能码 ── */
#define FC_READ_COILS               0x01
#define FC_READ_DISCRETE_INPUTS     0x02
#define FC_READ_HOLDING_REGISTERS   0x03
#define FC_READ_INPUT_REGISTERS     0x04
#define FC_WRITE_SINGLE_COIL        0x05
#define FC_WRITE_SINGLE_REGISTER    0x06
#define FC_WRITE_MULTIPLE_COILS     0x0F
#define FC_WRITE_MULTIPLE_REGISTERS 0x10

/* ── 异常码 ── */
#define EXC_ILLEGAL_FUNCTION    0x01
#define EXC_ILLEGAL_DATA_ADDR   0x02
#define EXC_ILLEGAL_DATA_VALUE  0x03
#define EXC_SLAVE_DEVICE_FAILURE 0x04

/* ── API ── */
void ModbusStore_Init(ModbusDataStore_t *store);
void ModbusServer_Init(ModbusDataStore_t *store);
void vModbusServerTask(void *pvParameters);

#endif /* __MODBUS_TCP_H */
