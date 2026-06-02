/**
 * dashboard.js —— 智能产线 Web 监控面板 (SSE 实时版)
 * 200ms 推送 + Canvas 工业趋势图 + 坐标标注 + 状态联动
 */
(function () {
  'use strict';

  var API_BASE = 'http://127.0.0.1:8080';
  var eventSource = null;
  var connected = false;

  // 趋势数据：最多保留 150 点 (200ms x 150 = 30 秒窗口)
  var trend = { t1: [], t2: [], hum: [], speed: [] };
  var MAX_PTS = 150;
  var lastDrawTime = 0;
  var drawThrottle = 200; // 图表重绘最低间隔 ms

  var chartCtx, chartW, chartH;

  var $ = function (id) { return document.getElementById(id); };

  /* ── 初始化 ── */
  function init() {
    document.querySelectorAll('.ctrl-btn[data-coil]').forEach(function (btn) {
      btn.addEventListener('click', function () {
        var coil = parseInt(btn.dataset.coil);
        fetch(API_BASE + '/api/toggle?coil=' + coil, { method: 'POST' }).catch(function () {});
      });
    });
    $('btnReset').addEventListener('click', function () {
      fetch(API_BASE + '/api/reset', { method: 'POST' }).catch(function () {});
    });
    $('connStatus').addEventListener('click', function () { connectSSE(); });

    initChart();
    setInterval(function () { $('clock').textContent = new Date().toLocaleTimeString(); }, 1000);
    connectSSE();
  }

  /* ── SSE + 序列号心跳 (不依赖TCP状态) ── */
  var lastSeq = -1;
  var lastSeqTime = 0;
  var heartbeatTimer = null;

  function heartbeatCheck() {
    var elapsed = Date.now() - lastSeqTime;
    if (connected && elapsed > 1500) {
      // 1.5 秒没收到新 seq → 服务器已停止
      connected = false;
      setStatus('offline');
      if (eventSource) { eventSource.close(); eventSource = null; }
      // 3 秒后尝试重连
      setTimeout(connectSSE, 3000);
    }
  }

  function connectSSE() {
    if (eventSource) { eventSource.close(); eventSource = null; }
    if (heartbeatTimer) { clearInterval(heartbeatTimer); heartbeatTimer = null; }
    lastSeq = -1; lastSeqTime = 0;
    setStatus('connecting');

    // 每 500ms 检查一次 seq 是否更新
    heartbeatTimer = setInterval(heartbeatCheck, 500);

    eventSource = new EventSource(API_BASE + '/api/stream');
    eventSource.onopen = function () {
      if (!connected) { connected = true; setStatus('online'); }
    };
    eventSource.onerror = function () {
      // onerror 在内置重连前触发，依赖 heartbeatCheck 做最终判断
    };
    eventSource.onmessage = function (e) {
      try {
        var data = JSON.parse(e.data);
        if (data.seq !== undefined && data.seq !== lastSeq) {
          lastSeq = data.seq;
          lastSeqTime = Date.now();
          if (!connected) { connected = true; setStatus('online'); }
        }
        updateUI(data);
      } catch (err) {}
    };
  }

  /* ── UI 更新 ── */
  function updateUI(data) {
    if (data.inputs) {
      var t1 = data.inputs[0] / 10, t2 = data.inputs[1] / 10, t3 = data.inputs[2] / 10;
      var hum = data.inputs[3] / 10, cur = data.inputs[4] / 10;
      var speed = data.inputs[5], count = data.inputs[6];

      $('vTemp1').textContent = t1.toFixed(1) + ' °C';
      $('vTemp2').textContent = t2.toFixed(1) + ' °C';
      $('vTemp3').textContent = t3.toFixed(1) + ' °C';
      $('vHum').textContent   = hum.toFixed(1) + ' %RH';
      $('vCurr').textContent  = cur.toFixed(2) + ' A';
      $('vSpeed').textContent = speed + ' RPM';
      $('vCount').textContent = Number(count).toLocaleString();

      // 趋势数据 (温度1, 湿度, 转速)
      trend.t1.push(t1); trend.hum.push(hum); trend.speed.push(speed / 30); // 转速缩放到可读范围
      [trend.t1, trend.hum, trend.speed].forEach(function (a) { if (a.length > MAX_PTS) a.shift(); });

      // 节流绘制
      var now = Date.now();
      if (now - lastDrawTime > drawThrottle) {
        lastDrawTime = now;
        drawChart();
      }

      // 转速颜色反馈
      var speedEl = $('vSpeed');
      if (speed > 100) { speedEl.style.color = '#7ee787'; }
      else { speedEl.style.color = '#8b949e'; }
    }

    // 线圈状态
    if (data.coils) {
      setBtn('btnConveyor', data.coils[0], '● 传送带运行', '传送带启动');
      setBtn('btnGreen',    data.coils[1], '● 绿灯 开', '绿灯');
      setBtn('btnRed',      data.coils[2], '● 红灯 开', '红灯');
      setBtn('btnBuzzer',   data.coils[3], '● 蜂鸣器 响', '蜂鸣器');
      setBtn('btnFan',      data.coils[4], '● 风扇 运行', '冷却风扇');
      setBtn('btnHeater',   data.coils[5], '● 加热中', '加热器');

      // 传送带状态指示器
      var statusEl = $('conveyorStatus');
      if (statusEl) {
        statusEl.textContent = data.coils[0] ? '▶ 传送带运行中' : '■ 传送带已停止';
        statusEl.style.color = data.coils[0] ? '#3fb950' : '#8b949e';
      }
      // 急停状态
      var estopEl = $('estopIndicator');
      if (estopEl) {
        estopEl.textContent = data.coils[6] ? '⚠ 急停已触发' : '';
        estopEl.style.display = data.coils[6] ? 'block' : 'none';
      }
    }

    if (data.alarmCount !== undefined) $('statAlarms').textContent = data.alarmCount;
    if (data.scanMs !== undefined) $('statScan').textContent = data.scanMs + 'ms';
  }

  function setBtn(id, on, onText, offText) {
    var btn = $(id);
    if (!btn) return;
    btn.textContent = on ? onText : offText;
    if (on) btn.classList.add('active'); else btn.classList.remove('active');
  }

  function setStatus(status) {
    var el = $('connStatus');
    el.className = 'conn-status ' + status;
    if (status === 'online')      el.textContent = '● 已连接';
    else if (status === 'offline') el.textContent = '● 未连接 (点击重连)';
    else                           el.textContent = '● 连接中...';
  }

  /* ── Canvas 工业趋势图 ── */
  function initChart() {
    var canvas = $('chart');
    var dpr = window.devicePixelRatio || 1;
    var rect = canvas.parentElement.getBoundingClientRect();
    chartW = rect.width;
    chartH = 210;
    canvas.width = chartW * dpr;
    canvas.height = chartH * dpr;
    canvas.style.width = chartW + 'px';
    canvas.style.height = chartH + 'px';
    chartCtx = canvas.getContext('2d');
    chartCtx.scale(dpr, dpr);
    drawChart();
  }

  function drawChart() {
    if (!chartCtx) return;
    var ctx = chartCtx, w = chartW, h = chartH;

    // 边距
    var ml = 44, mr = 10, mt = 12, mb = 22;
    var pw = w - ml - mr, ph = h - mt - mb;

    ctx.clearRect(0, 0, w, h);

    // 背景
    ctx.fillStyle = '#0d1117'; ctx.fillRect(ml, mt, pw, ph);

    // ── Y 轴网格 + 刻度 (温度 0~80°C) ──
    var yMin = 0, yMax = 80, ySteps = 4;
    ctx.fillStyle = '#8b949e'; ctx.font = '10px Consolas'; ctx.textAlign = 'right';
    for (var i = 0; i <= ySteps; i++) {
      var y = mt + ph - (ph / ySteps) * i;
      var val = yMin + (yMax - yMin) / ySteps * i;
      ctx.strokeStyle = '#161b22'; ctx.lineWidth = 1;
      ctx.beginPath(); ctx.moveTo(ml, y); ctx.lineTo(w - mr, y); ctx.stroke();
      ctx.fillText(val.toFixed(0), ml - 4, y + 3);
    }

    // ── X 轴时间刻度 ──
    ctx.textAlign = 'center';
    var totalSec = MAX_PTS * 0.2; // 每点 200ms → 总秒数
    for (var s = 0; s <= totalSec; s += 5) {
      var x = ml + (s / totalSec) * pw;
      ctx.fillStyle = '#484f58'; ctx.fillText(s + 's', x, h - mb + 14);
      ctx.strokeStyle = '#161b22'; ctx.beginPath(); ctx.moveTo(x, mt); ctx.lineTo(x, h - mb); ctx.stroke();
    }

    // ── 裁剪区域 ──
    ctx.save(); ctx.beginPath(); ctx.rect(ml, mt, pw, ph); ctx.clip();

    // ── 曲线 ──
    drawCurve(ctx, trend.t1,   0, 80, ml, mt, pw, ph, '#3fb950', MAX_PTS);
    drawCurve(ctx, trend.hum,  0, 80, ml, mt, pw, ph, '#d29922', MAX_PTS);
    drawCurve(ctx, trend.speed,0, 80, ml, mt, pw, ph, '#58a6ff', MAX_PTS);

    ctx.restore();

    // ── 图例 ──
    var lx = ml + 6, ly = mt + 4;
    [['T1 温度(°C)','#3fb950'], ['RH 湿度(%)','#d29922'], ['转速(÷30)','#58a6ff']].forEach(function (item) {
      ctx.fillStyle = item[1]; ctx.fillRect(lx, ly, 12, 9);
      ctx.fillStyle = '#c9d1d9'; ctx.font = '10px Consolas'; ctx.textAlign = 'left';
      ctx.fillText(item[0], lx + 16, ly + 9);
      lx += ctx.measureText(item[0]).width + 28;
    });
  }

  function drawCurve(ctx, data, ymin, ymax, ml, mt, pw, ph, color, maxPts) {
    var n = data.length;
    if (n < 2) return;
    var range = ymax - ymin;
    if (range <= 0) range = 1;
    ctx.strokeStyle = color; ctx.lineWidth = 2;
    ctx.beginPath();
    for (var i = 0; i < n; i++) {
      var x = ml + (i / (maxPts - 1)) * pw;
      var y = mt + ph - ((data[n - n + i] - ymin) / range) * ph;
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.stroke();
  }

  init();
})();
