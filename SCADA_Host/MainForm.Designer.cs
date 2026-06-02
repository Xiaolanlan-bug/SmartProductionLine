using System.Drawing;
using System.Windows.Forms;

namespace SCADA_Host
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) { components.Dispose(); }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();

            // ── 顶部连接栏 ──
            var pnlTop = new Panel { Location = new Point(0, 0), Size = new Size(1400, 44), BackColor = Color.FromArgb(40, 40, 50) };
            var lblIP = new Label { Text = "PLC IP:", ForeColor = Color.White, Location = new Point(12, 14), AutoSize = true };
            txtIP = new TextBox { Text = "127.0.0.1", Location = new Point(70, 11), Width = 110, BackColor = Color.FromArgb(60, 60, 70), ForeColor = Color.White };
            var lblPort = new Label { Text = "Port:", ForeColor = Color.White, Location = new Point(190, 14), AutoSize = true };
            txtPort = new TextBox { Text = "502", Location = new Point(230, 11), Width = 55, BackColor = Color.FromArgb(60, 60, 70), ForeColor = Color.White };
            btnConnect = new Button { Text = "连接", Location = new Point(300, 9), Width = 75, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 150, 80), ForeColor = Color.White };
            btnConnect.Click += btnConnect_Click;
            btnDisconnect = new Button { Text = "断开", Location = new Point(385, 9), Width = 75, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(180, 60, 60), ForeColor = Color.White };
            btnDisconnect.Click += btnDisconnect_Click;
            lblConnStatus = new Label { Text = "● 未连接", ForeColor = Color.Red, Location = new Point(480, 14), AutoSize = true, Font = new Font("微软雅黑", 10F, FontStyle.Bold) };
            pnlTop.Controls.AddRange(new Control[] { lblIP, txtIP, lblPort, txtPort, btnConnect, btnDisconnect, lblConnStatus });

            // ── 设备控制面板 (左) ──
            var gbControl = new GroupBox { Text = "设备控制", Location = new Point(10, 54), Size = new Size(320, 380), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            btnConveyor   = MakeButton("传送带启动", 15, 30, 135, 55, Color.FromArgb(0, 140, 80),  btnConveyor_Click);
            btnGreenLight = MakeButton("绿灯",         165,30, 135, 55, Color.FromArgb(0, 160, 0),   btnGreenLight_Click);
            btnRedLight   = MakeButton("红灯",         15, 100,135, 55, Color.FromArgb(200, 50, 50),  btnRedLight_Click);
            btnBuzzer     = MakeButton("蜂鸣器",       165,100,135, 55, Color.FromArgb(200, 150, 0),  btnBuzzer_Click);
            btnFan        = MakeButton("冷却风扇",     15, 170,135, 55, Color.FromArgb(30, 120, 200), btnFan_Click);
            btnHeater     = MakeButton("加热器",       165,170,135, 55, Color.FromArgb(220, 120, 0),  btnHeater_Click);
            btnEstop      = MakeButton("急停",         15, 240,285, 60, Color.Red,                     btnEstop_Click);
            btnReset      = MakeButton("复位",         15, 315,285, 40, Color.FromArgb(100, 100, 100), btnReset_Click);
            gbControl.Controls.AddRange(new Control[] { btnConveyor, btnGreenLight, btnRedLight, btnBuzzer, btnFan, btnHeater, btnEstop, btnReset });

            // ── 实时数据面板 (中) ──
            var gbData = new GroupBox { Text = "实时数据监控", Location = new Point(340, 54), Size = new Size(460, 250), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            var dataLabels = new (string title, Label lbl, Color color, int x, int y)[] {
                ("温度区1:", lblTemp1 = MakeDataLabel(), Color.Lime,   15, 30),
                ("温度区2:", lblTemp2 = MakeDataLabel(), Color.Cyan,   15, 65),
                ("温度区3:", lblTemp3 = MakeDataLabel(), Color.Aqua,   15, 100),
                ("湿度:",    lblHumidity = MakeDataLabel(), Color.Yellow, 230, 30),
                ("电机电流:",lblCurrent = MakeDataLabel(), Color.Orange, 230, 65),
                ("电机转速:",lblSpeed   = MakeDataLabel(), Color.Pink,   230, 100),
            };
            foreach (var dl in dataLabels)
            {
                var t = new Label { Text = dl.title, ForeColor = Color.Gray, Location = new Point(dl.x, dl.y), AutoSize = true, Font = new Font("微软雅黑", 12F) };
                dl.lbl.Location = new Point(dl.x + 90, dl.y);
                dl.lbl.Font = new Font("Consolas", 14F, FontStyle.Bold);
                dl.lbl.ForeColor = dl.color;
                gbData.Controls.Add(t);
                gbData.Controls.Add(dl.lbl);
            }
            // 产品计数
            lblProductCount = new Label { Text = "0", Location = new Point(350, 140), Font = new Font("Consolas", 22F, FontStyle.Bold), ForeColor = Color.Gold, AutoSize = true };
            gbData.Controls.Add(new Label { Text = "当日产量:", Location = new Point(230, 145), ForeColor = Color.Gray, AutoSize = true, Font = new Font("微软雅黑", 12F) });
            gbData.Controls.Add(lblProductCount);

            // ── 趋势图 (中下) ──
            var gbChart = new GroupBox { Text = "温度/湿度趋势", Location = new Point(340, 310), Size = new Size(460, 210), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            chartBox = new PictureBox { Location = new Point(10, 25), Size = new Size(440, 175), BackColor = Color.FromArgb(20, 20, 30) };
            chartBox.Paint += chartBox_Paint;
            gbChart.Controls.Add(chartBox);

            // ── 报警面板 (右) ──
            var gbAlarmSet = new GroupBox { Text = "报警阈值设定", Location = new Point(810, 54), Size = new Size(300, 180), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            txtTempHi = MakeSettingRow(gbAlarmSet, "温度高限(°C):", 30,  out var _);
            txtTempLo = MakeSettingRow(gbAlarmSet, "温度低限(°C):", 65,  out var _);
            txtHumHi  = MakeSettingRow(gbAlarmSet, "湿度高限(%):",  100, out var _);
            txtHumLo  = MakeSettingRow(gbAlarmSet, "湿度低限(%):",  135, out var _);
            txtTempHi.Text = "60.0"; txtTempLo.Text = "5.0"; txtHumHi.Text = "80.0"; txtHumLo.Text = "20.0";
            btnApplyAlarm = new Button { Text = "应用阈值", Location = new Point(100, 163), Width = 100, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 120, 200), ForeColor = Color.White };
            btnApplyAlarm.Click += btnApplyAlarm_Click;
            gbAlarmSet.Controls.Add(btnApplyAlarm);

            var gbAlarmLog = new GroupBox { Text = "报警日志", Location = new Point(810, 242), Size = new Size(300, 195), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            lbAlarmLog = new ListBox { Location = new Point(10, 25), Size = new Size(280, 160), BackColor = Color.FromArgb(20, 20, 30), ForeColor = Color.Orange, Font = new Font("Consolas", 9F) };
            gbAlarmLog.Controls.Add(lbAlarmLog);

            // ── 转速设定 (右下) ──
            var gbSpeedSet = new GroupBox { Text = "传动控制", Location = new Point(1120, 54), Size = new Size(265, 120), ForeColor = Color.White, Font = new Font("微软雅黑", 11F, FontStyle.Bold) };
            txtSpeedSet = new TextBox { Text = "1500", Location = new Point(15, 30), Width = 80, BackColor = Color.FromArgb(60, 60, 70), ForeColor = Color.White, Font = new Font("Consolas", 12F) };
            btnSpeedApply = new Button { Text = "设定转速", Location = new Point(105, 28), Width = 90, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(100, 80, 200), ForeColor = Color.White };
            btnSpeedApply.Click += btnSpeedApply_Click;
            var trkSpeed = new TrackBar { Location = new Point(15, 65), Width = 230, Minimum = 0, Maximum = 3000, Value = 1500, TickFrequency = 500 };
            trkSpeed.ValueChanged += (s, e) => txtSpeedSet.Text = trkSpeed.Value.ToString();
            gbSpeedSet.Controls.AddRange(new Control[] { txtSpeedSet, btnSpeedApply, trkSpeed, new Label { Text = "0", Location = new Point(15,90), ForeColor=Color.Gray, AutoSize=true }, new Label { Text = "3000 RPM", Location = new Point(205,90), ForeColor=Color.Gray, AutoSize=true } });

            // ── 底部状态栏 ──
            var pnlBottom = new Panel { Location = new Point(10, 530), Size = new Size(1380, 36), BackColor = Color.FromArgb(35, 35, 45) };
            lblScanInfo = new Label { Text = "扫描周期: --", ForeColor = Color.Gray, Location = new Point(10, 10), AutoSize = true, Font = new Font("Consolas", 9F) };
            lblAlarmCount = new Label { Text = "报警次数: 0", ForeColor = Color.Gray, Location = new Point(300, 10), AutoSize = true, Font = new Font("Consolas", 9F) };
            lblTime = new Label { Text = "", ForeColor = Color.Gray, Location = new Point(1050, 10), AutoSize = true, Font = new Font("Consolas", 9F) };
            pnlBottom.Controls.AddRange(new Control[] { lblScanInfo, lblAlarmCount, lblTime });

            // ── Timer ──
            timer1 = new Timer(this.components) { Interval = 500 };
            timer1.Tick += timer1_Tick;

            // ── Form ──
            this.Text = "SCADA 智能产线监控系统 v2.0";
            this.ClientSize = new Size(1400, 572);
            this.BackColor = Color.FromArgb(25, 25, 35);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.Controls.AddRange(new Control[] { pnlTop, gbControl, gbData, gbChart, gbAlarmSet, gbAlarmLog, gbSpeedSet, pnlBottom });
        }

        // 辅助：创建设备控制按钮
        private Button MakeButton(string text, int x, int y, int w, int h, Color back, System.EventHandler handler)
        {
            var btn = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White,
                Font = new Font("微软雅黑", 11F, FontStyle.Bold)
            };
            if (handler != null) btn.Click += handler;
            return btn;
        }

        // 辅助：创建数据标签
        private Label MakeDataLabel()
        {
            return new Label { Text = "---", AutoSize = true, Font = new Font("Consolas", 14F, FontStyle.Bold) };
        }

        // 辅助：创建设置行
        private TextBox MakeSettingRow(GroupBox gb, string title, int y, out Label lbl)
        {
            lbl = new Label { Text = title, Location = new Point(15, y), AutoSize = true, ForeColor = Color.Gray, Font = new Font("微软雅黑", 10F) };
            gb.Controls.Add(lbl);
            var tb = new TextBox { Location = new Point(140, y - 2), Width = 70, BackColor = Color.FromArgb(60, 60, 70), ForeColor = Color.White, Font = new Font("Consolas", 11F) };
            gb.Controls.Add(tb);
            return tb;
        }

        #endregion

        // ── 控件声明 ──
        private TextBox txtIP, txtPort, txtSpeedSet;
        private TextBox txtTempHi, txtTempLo, txtHumHi, txtHumLo;
        private Button btnConnect, btnDisconnect, btnApplyAlarm, btnSpeedApply;
        private Button btnConveyor, btnGreenLight, btnRedLight, btnBuzzer, btnFan, btnHeater, btnEstop, btnReset;
        private Label lblConnStatus, lblScanInfo, lblAlarmCount, lblTime;
        private Label lblTemp1, lblTemp2, lblTemp3, lblHumidity, lblCurrent, lblSpeed, lblProductCount;
        private ListBox lbAlarmLog;
        private PictureBox chartBox;
        private Timer timer1;
    }
}
