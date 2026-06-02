using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SCADA_Host
{
    public partial class MainForm : Form
    {
        private ModbusClient _client;
        private bool _connected;

        // 本地设备状态镜像
        private bool _conveyorOn, _greenLight, _redLight, _buzzer, _fan, _heater, _estop;

        // 趋势图历史数据（环形缓冲区）
        private readonly List<float> _historyT1 = new List<float>(600);
        private readonly List<float> _historyT2 = new List<float>(600);
        private readonly List<float> _historyH  = new List<float>(600);

        // 报警状态跟踪（防重复记录）
        private bool _alarmTempHi, _alarmTempLo, _alarmHumHi, _alarmHumLo;
        private int   _alarmCount;

        // 性能统计
        private DateTime _lastScan;
        private int _scanMs;

        public MainForm()
        {
            InitializeComponent();
        }

        // ══════════════════════════════════════════ 连接 / 断开 ══════════════════════════════════════════
        private void btnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                string ip = txtIP.Text.Trim();
                int port = int.Parse(txtPort.Text.Trim());
                _client = new ModbusClient();
                _client.Connect(ip, port);
                _connected = true;
                lblConnStatus.Text = "● 已连接";
                lblConnStatus.ForeColor = Color.Lime;
                timer1.Start();
                _lastScan = DateTime.Now;
                LogAlarm("系统启动，已连接 PLC");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnDisconnect_Click(object sender, EventArgs e)
        {
            timer1.Stop();
            _client?.Disconnect();
            _connected = false;
            lblConnStatus.Text = "● 未连接";
            lblConnStatus.ForeColor = Color.Red;
            LogAlarm("系统断开连接");
        }

        // ══════════════════════════════════════════ 定时轮询 (500ms) ══════════════════════════════════════════
        private void timer1_Tick(object sender, EventArgs e)
        {
            if (!_connected || _client == null || !_client.Connected) return;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();

                // ── 读取 Coils (0..6) ──
                var coils = _client.ReadCoils(0, 7);
                _conveyorOn = coils[0]; _greenLight = coils[1]; _redLight = coils[2];
                _buzzer = coils[3]; _fan = coils[4]; _heater = coils[5]; _estop = coils[6];
                UpdateButtonStates();

                // ── 读取 Input Registers (0..6) ──
                var inputs = _client.ReadInputRegisters(0, 7);
                float t1 = inputs[0] / 10f, t2 = inputs[1] / 10f, t3 = inputs[2] / 10f;
                float hum = inputs[3] / 10f, cur = inputs[4] / 10f;
                int speed = inputs[5], count = inputs[6];

                lblTemp1.Text     = $"{t1:F1} °C";
                lblTemp2.Text     = $"{t2:F1} °C";
                lblTemp3.Text     = $"{t3:F1} °C";
                lblHumidity.Text  = $"{hum:F1} %RH";
                lblCurrent.Text   = $"{cur:F2} A";
                lblSpeed.Text     = $"{speed} RPM";
                lblProductCount.Text = count.ToString("N0");

                // ── 趋势图数据 ──
                _historyT1.Add(t1); _historyT2.Add(t2); _historyH.Add(hum);
                int maxLen = 600;
                if (_historyT1.Count > maxLen) { _historyT1.RemoveAt(0); _historyT2.RemoveAt(0); _historyH.RemoveAt(0); }
                chartBox.Invalidate();

                // ── 报警检查 ──
                float thHi = float.Parse(txtTempHi.Text), thLo = float.Parse(txtTempLo.Text);
                float hhHi = float.Parse(txtHumHi.Text), hhLo = float.Parse(txtHumLo.Text);
                CheckAlarm(t1 > thHi, ref _alarmTempHi, $"温度过高: {t1:F1}°C > {thHi}°C", Color.Red);
                CheckAlarm(t1 < thLo, ref _alarmTempLo, $"温度过低: {t1:F1}°C < {thLo}°C", Color.Blue);
                CheckAlarm(hum > hhHi, ref _alarmHumHi, $"湿度过高: {hum:F1}% > {hhHi}%", Color.Orange);
                CheckAlarm(hum < hhLo, ref _alarmHumLo, $"湿度过低: {hum:F1}% < {hhLo}%", Color.Cyan);

                sw.Stop();
                _scanMs = (int)sw.ElapsedMilliseconds;
                lblScanInfo.Text = $"扫描周期: {_scanMs}ms";
                lblAlarmCount.Text = $"报警次数: {_alarmCount}";
                lblTime.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch (Exception ex)
            {
                LogAlarm($"通信错误: {ex.Message}");
            }
        }

        private void CheckAlarm(bool condition, ref bool flag, string msg, Color color)
        {
            if (condition && !flag)
            {
                flag = true;
                _alarmCount++;
                LogAlarm($"[ALARM] {msg}");
                FlashBorder(color);
            }
            else if (!condition && flag)
            {
                flag = false;
                LogAlarm($"[恢复] {msg.Replace("过","恢复")}");
            }
        }

        private async void FlashBorder(Color color)
        {
            var original = this.BackColor;
            for (int i = 0; i < 3; i++)
            {
                this.BackColor = color;
                await System.Threading.Tasks.Task.Delay(150);
                this.BackColor = original;
                await System.Threading.Tasks.Task.Delay(150);
            }
        }

        // ══════════════════════════════════════════ 设备控制按钮 ══════════════════════════════════════════
        private void btnConveyor_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            _client.WriteSingleCoil(0, !_conveyorOn);
            LogAlarm($"传送带 {(!_conveyorOn ? "启动" : "停止")}");
        }

        private void btnGreenLight_Click(object sender, EventArgs e)  => ToggleCoil(1, ref _greenLight, "绿灯");
        private void btnRedLight_Click(object sender, EventArgs e)    => ToggleCoil(2, ref _redLight, "红灯");
        private void btnBuzzer_Click(object sender, EventArgs e)      => ToggleCoil(3, ref _buzzer, "蜂鸣器");
        private void btnFan_Click(object sender, EventArgs e)         => ToggleCoil(4, ref _fan, "冷却风扇");
        private void btnHeater_Click(object sender, EventArgs e)      => ToggleCoil(5, ref _heater, "加热器");

        private void btnEstop_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            _client.WriteSingleCoil(6, true);
            LogAlarm("⚠ 急停按钮按下！所有设备停止！");
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            _client.WriteSingleCoil(6, false);
            _client.WriteSingleCoil(2, false); // 关红灯
            _client.WriteSingleCoil(3, false); // 关蜂鸣器
            LogAlarm("系统复位");
        }

        private void ToggleCoil(int addr, ref bool state, string name)
        {
            if (!EnsureConnected()) return;
            _client.WriteSingleCoil(addr, !state);
            LogAlarm($"{name} {(!state ? "开启" : "关闭")}");
        }

        private void btnApplyAlarm_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            try
            {
                ushort[] vals = {
                    (ushort)(float.Parse(txtTempHi.Text) * 10),
                    (ushort)(float.Parse(txtTempLo.Text) * 10),
                    (ushort)(float.Parse(txtHumHi.Text) * 10),
                    (ushort)(float.Parse(txtHumLo.Text) * 10)
                };
                _client.WriteMultipleRegisters(10, vals);
                LogAlarm("报警阈值已更新");
            }
            catch (Exception ex) { MessageBox.Show($"设置失败: {ex.Message}"); }
        }

        private void btnSpeedApply_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected()) return;
            try
            {
                int speed = int.Parse(txtSpeedSet.Text);
                _client.WriteSingleRegister(14, speed);
                LogAlarm($"转速设定: {speed} RPM");
            }
            catch (Exception ex) { MessageBox.Show($"设定失败: {ex.Message}"); }
        }

        // ══════════════════════════════════════════ UI 状态更新 ══════════════════════════════════════════
        private void UpdateButtonStates()
        {
            SetBtnState(btnConveyor,   _conveyorOn, "传送带运行", "传送带启动", Color.FromArgb(0, 200, 80), Color.FromArgb(0, 140, 80));
            SetBtnState(btnGreenLight, _greenLight, "绿灯 开",    "绿灯",       Color.FromArgb(0, 255, 0),   Color.FromArgb(0, 160, 0));
            SetBtnState(btnRedLight,   _redLight,   "红灯 开",    "红灯",       Color.FromArgb(255, 80, 80),  Color.FromArgb(200, 50, 50));
            SetBtnState(btnBuzzer,     _buzzer,     "蜂鸣器 响",  "蜂鸣器",     Color.FromArgb(255, 200, 0),  Color.FromArgb(200, 150, 0));
            SetBtnState(btnFan,        _fan,        "风扇 运行",  "冷却风扇",   Color.FromArgb(60, 180, 255), Color.FromArgb(30, 120, 200));
            SetBtnState(btnHeater,     _heater,     "加热中",     "加热器",     Color.FromArgb(255, 150, 20), Color.FromArgb(220, 120, 0));
            SetBtnState(btnEstop,      _estop,      "⚠ 急停中",  "急停",       Color.DarkRed,                Color.Red);
        }

        private void SetBtnState(Button btn, bool on, string onText, string offText, Color onColor, Color offColor)
        {
            btn.Text = on ? onText : offText;
            btn.BackColor = on ? onColor : offColor;
        }

        // ══════════════════════════════════════════ 趋势图绘制 ══════════════════════════════════════════
        private void chartBox_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = chartBox.Width, h = chartBox.Height;

            // 背景
            g.Clear(Color.FromArgb(20, 20, 30));

            // 网格
            var gridPen = new Pen(Color.FromArgb(40, 40, 55), 1);
            for (int i = 0; i <= 4; i++)
                g.DrawLine(gridPen, 0, i * h / 4, w, i * h / 4);

            // 数据曲线
            int count = Math.Min(Math.Min(_historyT1.Count, _historyT2.Count), _historyH.Count);
            if (count < 2) return;

            DrawCurve(g, _historyT1, w, h, count, Color.Lime);
            DrawCurve(g, _historyT2, w, h, count, Color.Cyan);
            DrawCurve(g, _historyH,  w, h, count, Color.Gold);

            // 图例
            int lx = 10, ly = 10;
            DrawLegend(g, ref lx, ly, "T1", Color.Lime);
            DrawLegend(g, ref lx, ly, "T2", Color.Cyan);
            DrawLegend(g, ref lx, ly, "RH", Color.Gold);
        }

        private void DrawCurve(Graphics g, List<float> data, int w, int h, int count, Color color)
        {
            if (data.Count < 2) return;
            float min = data.GetRange(data.Count - count, count).Min();
            float max = data.GetRange(data.Count - count, count).Max();
            if (Math.Abs(max - min) < 0.1f) { max += 5; min -= 5; }
            float range = max - min;
            var pen = new Pen(color, 2);

            var pts = new PointF[count];
            for (int i = 0; i < count; i++)
            {
                float x = (float)i / (count - 1) * w;
                float y = h - (data[data.Count - count + i] - min) / range * (h - 20) - 10;
                pts[i] = new PointF(x, y);
            }
            g.DrawLines(pen, pts);
        }

        private void DrawLegend(Graphics g, ref int x, int y, string text, Color color)
        {
            g.FillRectangle(new SolidBrush(color), x, y, 16, 10);
            g.DrawString(text, new Font("Consolas", 9), new SolidBrush(Color.White), x + 20, y - 2);
            x += 80;
        }

        // ══════════════════════════════════════════ 工具方法 ══════════════════════════════════════════
        private bool EnsureConnected()
        {
            if (!_connected || _client == null || !_client.Connected)
            {
                MessageBox.Show("请先连接 PLC！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private void LogAlarm(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            lbAlarmLog.Items.Insert(0, line);
            if (lbAlarmLog.Items.Count > 500) lbAlarmLog.Items.RemoveAt(lbAlarmLog.Items.Count - 1);
        }
    }
}
