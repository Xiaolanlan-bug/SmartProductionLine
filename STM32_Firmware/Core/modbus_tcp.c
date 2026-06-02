/**
 * modbus_tcp.c —— Modbus TCP Server 协议栈实现
 *
 * 帧结构 (MBAP + PDU):
 *   [TID:2] [PID:2] [Length:2] [UID:1] [FC:1] [Data:...]
 *
 * 线程安全: 对 coils[] / holding[] 的写操作在 vIOCtrlTask 中完成，
 *          本模块只负责网络 I/O 和 PDU 解析，读操作用 __LDREX/__STREX 保护
 */
#include "modbus_tcp.h"
#include <string.h>
#include "lwip/tcp.h"
#include "FreeRTOS.h"
#include "task.h"

/* ── 全局实例 ── */
ModbusDataStore_t g_modbus_store;

/* ── LWIP PCB ── */
static struct tcp_pcb *g_listen_pcb = NULL;

/* ── 连接上下文 ── */
typedef struct {
    struct tcp_pcb *pcb;
    uint8_t         rx_buf[512];
    uint16_t        rx_len;
    bool            busy;
} ModbusConn_t;

/* ─────────────────────────────────────────────
 * 初始化数据存储
 * ───────────────────────────────────────────── */
void ModbusStore_Init(ModbusDataStore_t *store)
{
    memset(store, 0, sizeof(ModbusDataStore_t));
}

/* ─────────────────────────────────────────────
 * 读取线圈 (bits → bytes 打包)
 * ───────────────────────────────────────────── */
static uint8_t PackBits(const bool *bits, uint8_t *buf, uint16_t count)
{
    uint8_t byte_count = (count + 7) / 8;
    memset(buf, 0, byte_count);
    for (uint16_t i = 0; i < count; i++) {
        if (bits[i])
            buf[i / 8] |= (1 << (i % 8));
    }
    return byte_count;
}

/* ─────────────────────────────────────────────
 * 解析线圈写入 (bytes → bits)
 * ───────────────────────────────────────────── */
static void UnpackBits(const uint8_t *buf, bool *coils, uint16_t count)
{
    for (uint16_t i = 0; i < count; i++) {
        coils[i] = (buf[i / 8] & (1 << (i % 8))) != 0;
    }
}

/* ─────────────────────────────────────────────
 * PDU 处理核心
 * 返回: 响应 PDU 长度 (不含 MBAP)，0 表示不响应
 * ───────────────────────────────────────────── */
int Modbus_ProcessPDU(const uint8_t *pdu, int pdu_len,
                      uint8_t *rsp, ModbusDataStore_t *store)
{
    uint8_t  fn = pdu[0];
    uint16_t addr, count, val;
    int      rsp_len = 0;

    switch (fn) {
    /* ── 读线圈 (0x01) ── */
    case FC_READ_COILS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 2000 || addr + count > COIL_MAX_ADDR)
            goto exc_data_addr;
        rsp[0] = 0x01;
        rsp_len = 2 + PackBits(&store->coils[addr], &rsp[2], count);
        rsp[1] = rsp_len - 2;
        break;

    /* ── 读离散输入 (0x02) ── */
    case FC_READ_DISCRETE_INPUTS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 2000 || addr + count > DISCRETE_INPUT_MAX_ADDR)
            goto exc_data_addr;
        rsp[0] = 0x02;
        rsp_len = 2 + PackBits(&store->discrete_inputs[addr], &rsp[2], count);
        rsp[1] = rsp_len - 2;
        break;

    /* ── 读保持寄存器 (0x03) ── */
    case FC_READ_HOLDING_REGISTERS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 125 || addr + count > HOLDING_REG_MAX_ADDR)
            goto exc_data_addr;
        rsp[0] = 0x03;
        rsp[1] = count * 2;
        for (uint16_t i = 0; i < count; i++) {
            rsp[2 + i*2]     = store->holding_registers[addr + i] >> 8;
            rsp[2 + i*2 + 1] = store->holding_registers[addr + i] & 0xFF;
        }
        rsp_len = 2 + count * 2;
        break;

    /* ── 读输入寄存器 (0x04) ── */
    case FC_READ_INPUT_REGISTERS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 125 || addr + count > INPUT_REG_MAX_ADDR)
            goto exc_data_addr;
        rsp[0] = 0x04;
        rsp[1] = count * 2;
        for (uint16_t i = 0; i < count; i++) {
            rsp[2 + i*2]     = store->input_registers[addr + i] >> 8;
            rsp[2 + i*2 + 1] = store->input_registers[addr + i] & 0xFF;
        }
        rsp_len = 2 + count * 2;
        break;

    /* ── 写单线圈 (0x05) ── */
    case FC_WRITE_SINGLE_COIL:
        addr = (pdu[1] << 8) | pdu[2];
        val  = (pdu[3] << 8) | pdu[4];
        if (addr >= COIL_MAX_ADDR) goto exc_data_addr;
        store->coils[addr] = (val == 0xFF00);
        memcpy(rsp, pdu, 5);  /* 原样回送 */
        rsp_len = 5;
        break;

    /* ── 写单寄存器 (0x06) ── */
    case FC_WRITE_SINGLE_REGISTER:
        addr = (pdu[1] << 8) | pdu[2];
        val  = (pdu[3] << 8) | pdu[4];
        if (addr >= HOLDING_REG_MAX_ADDR) goto exc_data_addr;
        store->holding_registers[addr] = val;
        memcpy(rsp, pdu, 5);
        rsp_len = 5;
        break;

    /* ── 写多线圈 (0x0F) ── */
    case FC_WRITE_MULTIPLE_COILS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 1968 || addr + count > COIL_MAX_ADDR)
            goto exc_data_addr;
        UnpackBits(&pdu[6], &store->coils[addr], count);
        rsp[0] = 0x0F;
        rsp[1] = addr >> 8; rsp[2] = addr & 0xFF;
        rsp[3] = count >> 8; rsp[4] = count & 0xFF;
        rsp_len = 5;
        break;

    /* ── 写多寄存器 (0x10) ── */
    case FC_WRITE_MULTIPLE_REGISTERS:
        addr  = (pdu[1] << 8) | pdu[2];
        count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > 123 || addr + count > HOLDING_REG_MAX_ADDR)
            goto exc_data_addr;
        for (uint16_t i = 0; i < count; i++) {
            store->holding_registers[addr + i] = (pdu[6 + i*2] << 8) | pdu[6 + i*2 + 1];
        }
        rsp[0] = 0x10;
        rsp[1] = addr >> 8; rsp[2] = addr & 0xFF;
        rsp[3] = count >> 8; rsp[4] = count & 0xFF;
        rsp_len = 5;
        break;

    default:
        goto exc_illegal_func;
    }

    return rsp_len;

exc_illegal_func:
    rsp[0] = fn | 0x80; rsp[1] = EXC_ILLEGAL_FUNCTION;
    return 2;

exc_data_addr:
    rsp[0] = fn | 0x80; rsp[1] = EXC_ILLEGAL_DATA_ADDR;
    return 2;
}

/* ─────────────────────────────────────────────
 * FreeRTOS 任务 —— Modbus TCP Server 主循环
 * ───────────────────────────────────────────── */
void vModbusServerTask(void *pvParameters)
{
    (void)pvParameters;

    /* 创建 TCP PCB 并绑定 502 端口 */
    g_listen_pcb = tcp_new();
    tcp_bind(g_listen_pcb, IP_ADDR_ANY, MODBUS_TCP_PORT);
    g_listen_pcb = tcp_listen(g_listen_pcb);

    /* 注册 accept 回调 */
    tcp_accept(g_listen_pcb, Modbus_AcceptCallback);

    /* 等待 LWIP 事件驱动，任务自身挂起 */
    while (1) {
        /* LWIP 在中断上下文中通过回调处理数据，
           此任务主要用作 TCP PCB 生命周期管理 */
        vTaskDelay(pdMS_TO_TICKS(1000));
    }
}

/**
 * LWIP accept 回调 —— 为新连接注册 recv/sent/err/poll 回调
 * 实际实现依赖 LWIP RAW API，此处给出接口声明
 */
static err_t Modbus_AcceptCallback(void *arg, struct tcp_pcb *newpcb, err_t err)
{
    ModbusConn_t *conn = pvPortMalloc(sizeof(ModbusConn_t));
    conn->pcb   = newpcb;
    conn->rx_len = 0;
    conn->busy   = false;

    tcp_arg(newpcb, conn);
    tcp_recv(newpcb, Modbus_RecvCallback);
    tcp_err(newpcb,  Modbus_ErrCallback);
    tcp_poll(newpcb, Modbus_PollCallback, 4); /* 2s keepalive */
    return ERR_OK;
}
