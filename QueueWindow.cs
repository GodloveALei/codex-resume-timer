using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ResumeTimerForm : Form
{
    internal static readonly Color Paper = Color.FromArgb(248, 245, 255);
    internal static readonly Color Ink = Color.FromArgb(45, 33, 72);
    internal static readonly Color Muted = Color.FromArgb(98, 82, 126);
    internal static readonly Color Violet = Color.FromArgb(97, 62, 171);
    private static readonly Color Lavender = Color.FromArgb(231, 219, 255);
    private static readonly Color FieldFill = Color.FromArgb(251, 249, 255);
    private static readonly Color FieldBorder = Color.FromArgb(214, 202, 233);
    private static readonly Color LanguageSurface = Color.FromArgb(246, 240, 255);
    private const int SetRedrawMessage = 0x000B;
    private const uint RefreshWindowAndChildren = 0x0485; // Invalidate, erase, include children and frame.

    private readonly TextBox link = new TextBox { MaxLength = 4096, Dock = DockStyle.Fill };
    private readonly TextBox alias = new TextBox { MaxLength = 80, Dock = DockStyle.Fill };
    private readonly TextBox message = new TextBox
    {
        Dock = DockStyle.Top, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
        MaxLength = 8000, Height = 49
    };
    private readonly NumericUpDown hours = Number(168, 1, "延迟小时数");
    private readonly NumericUpDown minutes = Number(59, 0, "延迟分钟数");
    private readonly CheckBox keepAwake = new CheckBox { Text = "有定时时防止自动睡眠", Checked = true, AutoSize = true };
    private readonly Button add = MakeButton("添加定时", Color.White, Violet);
    private readonly Button paste = MakeButton("粘贴", Violet, Color.FromArgb(242, 234, 255));
    private readonly Label notice = LabelText("", 9F, Muted);
    private readonly Label summary = LabelText("", 9F, Muted);
    private readonly Label powerNote = LabelText("", 9F, Muted);
    private readonly Label empty = LabelText("", 10.5F, Muted);
    private readonly Label titlePreview = LabelText("", 8.8F, Muted);
    private readonly RoundedButton chinese = MakeButton("中文", Color.White, Violet, LanguageSurface);
    private readonly RoundedButton english = MakeButton("EN", Violet, LanguageSurface, LanguageSurface);
    private readonly List<Action> translations = new List<Action>();
    private readonly TableLayoutPanel list = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 12000 };
    private readonly Timer clock = new Timer { Interval = 250 };
    private readonly Timer titleTimer = new Timer { Interval = 300 };
    private readonly List<ScheduleRow> jobs = new List<ScheduleRow>();
    private UiText noticeMessage = "";
    private string previewTitle;
    private string lookupLink;
    private Task<string> titleLookup;
    private bool languageApplied;
    private bool binding;
    private bool sleepInhibited;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr value, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr window, IntPtr rectangle, IntPtr region, uint flags);

    public ResumeTimerForm()
    {
        Text = "Codex 定时继续";
        Font = new Font("Microsoft YaHei UI", 9.5F);
        ForeColor = Ink;
        BackColor = Paper;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(836, 616);
        Size = MinimumSize;
        using (var icon = typeof(ResumeTimerForm).Assembly.GetManifestResourceStream("CodexResumeTimer.ico"))
            Icon = new Icon(icon);

        var page = Grid(1, new Padding(21, 16, 21, 12));
        page.Dock = DockStyle.Fill;
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new RoundedPanel(Lavender, 22) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        var banner = Grid(3, new Padding(22, 10, 12, 10));
        banner.Dock = DockStyle.Fill;
        banner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        banner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        banner.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        banner.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        var words = Grid(1, Padding.Empty);
        words.Dock = DockStyle.Fill;
        words.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        words.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        var title = TranslatedLabel("Codex 定时继续", "Codex Resume Timer", 22F, Ink, FontStyle.Bold);
        title.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        words.Controls.Add(title, 0, 0);
        words.Controls.Add(TranslatedLabel("为每个对话定时发送消息。", "Schedule a message for each chat.", 10F, Muted), 0, 1);
        banner.Controls.Add(words, 0, 0);
        banner.Controls.Add(new AlarmIllustration { Dock = DockStyle.Fill }, 1, 0);
        banner.Controls.Add(BuildLanguageSwitch(), 2, 0);
        header.Controls.Add(banner);
        page.Controls.Add(header, 0, 0);

        var work = Grid(2, Padding.Empty);
        work.Dock = DockStyle.Fill;
        work.Margin = Padding.Empty;
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 304));
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var addPanel = new RoundedPanel(Color.White, 17) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 14, 0) };
        addPanel.Controls.Add(BuildEntry());
        work.Controls.Add(addPanel, 0, 0);
        var listPanel = new RoundedPanel(Color.White, 17) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        listPanel.Controls.Add(BuildList());
        work.Controls.Add(listPanel, 1, 0);
        page.Controls.Add(work, 0, 1);

        var footer = Flow(keepAwake, powerNote);
        footer.Margin = new Padding(0, 8, 0, 0);
        footer.Padding = new Padding(5, 3, 5, 0);
        page.Controls.Add(footer, 0, 2);

        Controls.Add(page);
        AcceptButton = add;
        BindText(paste, "粘贴", "Paste");
        BindText(add, "添加定时", "Add timer");
        BindText(keepAwake, "有定时时防止自动睡眠", "Keep awake while timers are active");
        BindText(empty, "列表还是空的\n添加对话和延迟后，可在这里查看倒计时。",
            "No timers yet.\nAdd a chat and a delay to start a countdown.");
        translations.Add(() =>
        {
            link.AccessibleName = UiText.Get("Codex 对话链接或 ID", "Codex chat link or ID");
            alias.AccessibleName = UiText.Get("对话备注（选填）", "Chat label (optional)");
            message.AccessibleName = UiText.Get("发送文本", "Message to send");
            hours.AccessibleName = UiText.Get("延迟小时数", "Delay in hours");
            minutes.AccessibleName = UiText.Get("延迟分钟数", "Delay in minutes");
        });

        paste.Click += (sender, args) => PasteLink();
        link.TextChanged += (sender, args) => LinkChanged();
        titleTimer.Tick += async (sender, args) => await PreviewTitleAsync();
        add.Click += async (sender, args) => await AddAsync();
        keepAwake.CheckedChanged += (sender, args) => UpdateSleepRequest();
        clock.Tick += (sender, args) => Tick();
        SetLanguage(false);
        clock.Start();
    }

    private Control BuildLanguageSwitch()
    {
        var tray = new RoundedPanel(LanguageSurface, 11)
        {
            Size = new Size(108, 34), Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(0, 4, 0, 0), Padding = new Padding(3)
        };
        var selector = Grid(2, Padding.Empty);
        selector.Dock = DockStyle.Fill;
        selector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        selector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        chinese.Dock = english.Dock = DockStyle.Fill;
        chinese.Margin = new Padding(0, 0, 1, 0);
        english.Margin = new Padding(1, 0, 0, 0);
        chinese.AccessibleName = "中文";
        english.AccessibleName = "English";
        chinese.Click += (sender, args) => SetLanguage(false);
        english.Click += (sender, args) => SetLanguage(true);
        selector.Controls.Add(chinese, 0, 0);
        selector.Controls.Add(english, 1, 0);
        tray.Controls.Add(selector);
        return tray;
    }

    private void SetLanguage(bool useEnglish)
    {
        if (languageApplied && UiText.English == useEnglish)
            return;

        IntPtr window = IsHandleCreated && Visible ? Handle : IntPtr.Zero;
        var layouts = new List<Control>();
        var queueLayouts = new List<Control>();
        if (window != IntPtr.Zero)
            SendMessage(window, SetRedrawMessage, IntPtr.Zero, IntPtr.Zero);

        try
        {
            SuspendLayouts(this, layouts, queueLayouts);
            UiText.English = useEnglish;
            Text = UiText.Get("Codex 定时继续", "Codex Resume Timer");
            UpdateLanguageButton(chinese, !useEnglish);
            UpdateLanguageButton(english, useEnglish);
            foreach (var translate in translations)
                translate();
            UpdateTitlePreview();
            notice.Text = noticeMessage.Text;
            foreach (var row in jobs)
                row.RefreshLanguage();
            UpdateQueue();
            languageApplied = true;
        }
        finally
        {
            try
            {
                // The queue rows use fixed geometry for both languages.
                for (int i = queueLayouts.Count - 1; i >= 0; i--)
                    queueLayouts[i].ResumeLayout(false);
                for (int i = layouts.Count - 1; i >= 0; i--)
                    layouts[i].ResumeLayout(true);
            }
            finally
            {
                if (window != IntPtr.Zero)
                {
                    SendMessage(window, SetRedrawMessage, new IntPtr(1), IntPtr.Zero);
                    RedrawWindow(window, IntPtr.Zero, IntPtr.Zero, RefreshWindowAndChildren);
                }
            }
        }
    }

    private void SuspendLayouts(Control control, List<Control> layouts, List<Control> queueLayouts)
    {
        if (!control.HasChildren)
            return;

        if (control == list)
            layouts = queueLayouts;
        control.SuspendLayout();
        layouts.Add(control);
        foreach (Control child in control.Controls)
            SuspendLayouts(child, layouts, queueLayouts);
    }

    private static void UpdateLanguageButton(RoundedButton button, bool selected)
    {
        button.SetColors(selected ? Color.White : Violet, selected ? Violet : LanguageSurface);
        button.AccessibleDescription = selected ? UiText.Get("当前语言", "Current language") : null;
    }

    private void BindText(Control control, string chineseText, string englishText)
    {
        translations.Add(() => control.Text = UiText.Get(chineseText, englishText));
    }

    private Label TranslatedLabel(string chineseText, string englishText, float size, Color color,
        FontStyle style = FontStyle.Regular)
    {
        var label = LabelText("", size, color, style);
        BindText(label, chineseText, englishText);
        return label;
    }

    private Control BuildEntry()
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent };
        var entry = Grid(1, new Padding(18, 13, 18, 12));
        entry.Dock = DockStyle.Top;
        entry.AutoSize = true;
        entry.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        entry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var heading = TranslatedLabel("添加对话", "Add a chat", 15F, Ink, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 9);
        entry.Controls.Add(heading);

        entry.Controls.Add(FieldLabel("对话链接或 ID", "Chat link or ID"));
        var linkRow = Grid(2, Padding.Empty);
        linkRow.Height = 30;
        linkRow.Dock = DockStyle.Top;
        linkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        linkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        var linkFrame = InputFrame(link, 30);
        linkFrame.Dock = DockStyle.Fill;
        linkFrame.Margin = new Padding(0, 0, 7, 0);
        paste.Dock = DockStyle.Fill;
        paste.Margin = Padding.Empty;
        linkRow.Controls.Add(linkFrame, 0, 0);
        linkRow.Controls.Add(paste, 1, 0);
        entry.Controls.Add(linkRow);

        titlePreview.AutoSize = false;
        titlePreview.AutoEllipsis = true;
        titlePreview.Dock = DockStyle.Top;
        titlePreview.Height = 18;
        titlePreview.Margin = new Padding(0, 3, 0, 8);
        entry.Controls.Add(titlePreview);

        entry.Controls.Add(FieldLabel("备注（选填）", "Label (optional)"));
        var aliasFrame = InputFrame(alias, 29);
        aliasFrame.Dock = DockStyle.Top;
        aliasFrame.Margin = new Padding(0, 0, 0, 9);
        entry.Controls.Add(aliasFrame);

        entry.Controls.Add(FieldLabel("发送文本（若留空则发送「继续」）", "Message (blank sends Continue)"));
        var messageFrame = InputFrame(message, 49);
        messageFrame.Dock = DockStyle.Top;
        messageFrame.Margin = new Padding(0, 0, 0, 9);
        entry.Controls.Add(messageFrame);

        entry.Controls.Add(FieldLabel("延迟发送", "Send after"));
        var hourFrame = InputFrame(hours, 29);
        var minuteFrame = InputFrame(minutes, 29);
        hourFrame.Width = minuteFrame.Width = 65;
        hourFrame.Margin = minuteFrame.Margin = new Padding(0, 0, 6, 0);
        var hourLabel = TranslatedLabel("小时", "hr", 9.5F, Muted);
        var minuteLabel = TranslatedLabel("分钟", "min", 9.5F, Muted);
        hourLabel.AutoSize = minuteLabel.AutoSize = false;
        hourLabel.Size = new Size(40, 29);
        minuteLabel.Size = new Size(42, 29);
        hourLabel.TextAlign = minuteLabel.TextAlign = ContentAlignment.MiddleLeft;
        hourLabel.Margin = new Padding(0, 0, 5, 0);
        minuteLabel.Margin = Padding.Empty;
        entry.Controls.Add(Flow(hourFrame, hourLabel, minuteFrame, minuteLabel));

        add.Anchor = AnchorStyles.Top;
        add.Size = new Size(174, 36);
        add.Margin = new Padding(0, 13, 0, 8);
        entry.Controls.Add(add);
        notice.MaximumSize = new Size(240, 0);
        notice.Margin = new Padding(0, 0, 0, 4);
        notice.AccessibleRole = AccessibleRole.StaticText;
        notice.Visible = false;
        entry.Controls.Add(notice);
        scroll.Controls.Add(entry);
        return scroll;
    }

    private Label FieldLabel(string chineseText, string englishText)
    {
        var label = TranslatedLabel(chineseText, englishText, 9.5F, Ink, FontStyle.Bold);
        label.Margin = new Padding(0, 0, 0, 4);
        return label;
    }

    private static RoundedPanel InputFrame(Control input, int height)
    {
        var numeric = input as NumericUpDown;
        if (numeric != null)
            numeric.BorderStyle = BorderStyle.None;
        else
            ((TextBox)input).BorderStyle = BorderStyle.None;

        var frame = new RoundedPanel(FieldFill, 7)
        {
            Height = height, Outline = FieldBorder, BackColor = Color.White, Margin = Padding.Empty,
            Padding = numeric != null ? new Padding(5, 6, 5, 3) : new Padding(8, 6, 8, 4)
        };
        input.BackColor = FieldFill;
        input.ForeColor = Ink;
        input.Margin = Padding.Empty;
        input.Dock = DockStyle.Fill;
        frame.Controls.Add(input);
        frame.Enter += (sender, args) => { frame.Outline = Violet; frame.Invalidate(); };
        frame.Leave += (sender, args) => { frame.Outline = FieldBorder; frame.Invalidate(); };
        frame.Click += (sender, args) => input.Focus();
        return frame;
    }

    private Control BuildList()
    {
        var schedules = Grid(1, new Padding(15, 14, 14, 10));
        schedules.Dock = DockStyle.Fill;
        schedules.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        schedules.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var legend = Grid(2, Padding.Empty);
        legend.AutoSize = true;
        legend.Dock = DockStyle.Top;
        legend.Margin = new Padding(2, 0, 5, 10);
        legend.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        legend.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        legend.Controls.Add(TranslatedLabel("定时列表", "Timers", 15F, Ink, FontStyle.Bold), 0, 0);
        summary.Anchor = AnchorStyles.Right;
        legend.Controls.Add(summary, 1, 0);
        schedules.Controls.Add(legend, 0, 0);

        var scroll = new Panel { AutoScroll = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var emptyPanel = new RoundedPanel(Paper, 12) { Height = 96, Dock = DockStyle.Top };
        empty.Padding = new Padding(16, 14, 16, 14);
        empty.TextAlign = ContentAlignment.MiddleCenter;
        empty.Dock = DockStyle.Fill;
        empty.AutoSize = false;
        emptyPanel.Controls.Add(empty);
        scroll.Controls.Add(list);
        scroll.Controls.Add(emptyPanel);
        schedules.Controls.Add(scroll, 0, 1);
        return schedules;
    }

    private void PasteLink()
    {
        try
        {
            link.Text = Clipboard.GetText().Trim();
            link.Focus();
        }
        catch (ExternalException)
        {
            SetNotice(new UiText("暂时无法读剪贴板，请试用 Ctrl+V。", "Clipboard unavailable. Try Ctrl+V."), true);
        }
    }

    private void LinkChanged()
    {
        titleTimer.Stop();
        lookupLink = previewTitle = null;
        titleLookup = null;
        UpdateTitlePreview();
        if (!binding && !String.IsNullOrWhiteSpace(link.Text))
            titleTimer.Start();
    }

    private async Task PreviewTitleAsync()
    {
        titleTimer.Stop();
        Task<string> lookup = null;
        try
        {
            lookup = LookupTitleAsync(ChatTarget.Parse(link.Text));
            string title = await lookup;
            if (!IsDisposed && ReferenceEquals(lookup, titleLookup))
            {
                previewTitle = title;
                UpdateTitlePreview();
            }
        }
        catch (Exception)
        {
            // The add action reports lookup errors. Partial links are normal while typing.
        }
    }

    private Task<string> LookupTitleAsync(ChatTarget target)
    {
        if (lookupLink != target.Link || titleLookup == null || titleLookup.IsFaulted || titleLookup.IsCanceled)
        {
            lookupLink = target.Link;
            titleLookup = ResumeConnection.CheckAsync(target);
        }
        return titleLookup;
    }

    private void UpdateTitlePreview()
    {
        titlePreview.Text = String.IsNullOrWhiteSpace(previewTitle)
            ? UiText.Get("在目标对话按 Ctrl+Alt+L 复制链接", "Copy the chat link with Ctrl+Alt+L")
            : previewTitle.Trim();
        string tooltip = previewTitle ?? "";
        if (tips.GetToolTip(titlePreview) != tooltip)
            tips.SetToolTip(titlePreview, tooltip);
    }

    private async Task AddAsync()
    {
        if (binding)
            return;

        try
        {
            ChatTarget target = ChatTarget.Parse(link.Text);
            var delay = TimeSpan.FromMinutes((double)(hours.Value * 60 + minutes.Value));
            if (delay <= TimeSpan.Zero)
                throw new ArgumentException(UiText.Get("请至少设置 1 分钟延迟。", "Set a delay of at least 1 minute."));
            if (jobs.Any(job => job.IsActive && job.Target.Link == target.Link))
                throw new ArgumentException(UiText.Get("此对话已有定时。可删除原定时后重新添加。",
                    "This chat already has a timer. Remove it to schedule again."));

            string name = alias.Text.Trim();
            string prompt = String.IsNullOrWhiteSpace(message.Text) ? UiText.Get("继续", "Continue") : message.Text;
            if (prompt.IndexOf('\0') >= 0 || prompt.Length > message.MaxLength)
                throw new ArgumentException(UiText.Get("发送文本过长或包含无效字符。", "The message is too long or contains an invalid character."));

            binding = true;
            titleTimer.Stop();
            add.Enabled = paste.Enabled = false;
            link.ReadOnly = alias.ReadOnly = message.ReadOnly = true;
            hours.Enabled = minutes.Enabled = false;
            SetNotice(new UiText("正在验证目标对话…", "Checking the target chat…"), false);
            string codexTitle = await LookupTitleAsync(target);
            if (IsDisposed)
                return;

            var row = new ScheduleRow(target, name, codexTitle, prompt, DateTimeOffset.UtcNow.Add(delay), tips, Remove);
            jobs.Add(row);
            list.Controls.Add(row);
            UpdateQueue();
            link.Clear();
            alias.Clear();
            message.Clear();
            SetNotice(new UiText("已添加定时。", "Timer added."), false);
        }
        catch (Exception error)
        {
            if (!IsDisposed)
                SetNotice(error.Message, true);
        }
        finally
        {
            binding = false;
            if (!IsDisposed)
            {
                add.Enabled = paste.Enabled = true;
                link.ReadOnly = alias.ReadOnly = message.ReadOnly = false;
                hours.Enabled = minutes.Enabled = true;
            }
        }
    }

    private void Remove(ScheduleRow row)
    {
        if (row.State == ScheduleState.Sending || !jobs.Remove(row))
            return;
        list.Controls.Remove(row);
        row.Dispose();
        UpdateQueue();
    }

    private void Tick()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (var row in jobs.ToArray())
        {
            if (row.State != ScheduleState.Waiting)
                continue;
            if (row.SendAt > now)
                row.UpdateCountdown(now);
            else
                StartSend(row);
        }
    }

    private async void StartSend(ScheduleRow row)
    {
        row.SetState(ScheduleState.Sending, new UiText("正在向对话提交消息。", "Submitting the message to the chat."));
        UpdateQueue();
        DeliveryReceipt result;
        try
        {
            result = await ResumeConnection.SendAsync(row.Target, row.Message);
        }
        catch (Exception error)
        {
            result = new DeliveryReceipt(DeliveryState.Failed, error.Message);
        }

        if (!IsDisposed)
        {
            row.ShowReceipt(result);
            UpdateQueue();
        }
    }

    private void UpdateQueue()
    {
        empty.Parent.Visible = jobs.Count == 0;
        int waiting = jobs.Count(job => job.State == ScheduleState.Waiting);
        int sending = jobs.Count(job => job.State == ScheduleState.Sending);
        summary.Text = jobs.Count == 0 ? UiText.Get("0 项", "0 timers") :
            String.Format(UiText.Get("{0} 项等待 · {1} 项发送中", "{0} waiting · {1} sending"), waiting, sending);
        UpdateSleepRequest();
    }

    private void UpdateSleepRequest()
    {
        bool needed = keepAwake.Checked && jobs.Any(job => job.IsActive);
        if (needed && !sleepInhibited)
            sleepInhibited = SetThreadExecutionState(0x80000001) != 0;
        if (!needed)
            ReleaseSleepRequest();
        powerNote.Text = needed && !sleepInhibited
            ? UiText.Get("Windows 未能启用防睡眠", "Windows could not prevent sleep")
            : UiText.Get("建议保持 Codex 运行，可最小化或锁屏", "Keep Codex running. You can minimize it or lock Windows.");
    }

    private void ReleaseSleepRequest()
    {
        if (sleepInhibited)
        {
            SetThreadExecutionState(0x80000000);
            sleepInhibited = false;
        }
    }

    private void SetNotice(UiText message, bool error)
    {
        notice.ForeColor = error ? Color.FromArgb(151, 47, 67) : Muted;
        noticeMessage = message;
        notice.Text = message.Text;
        notice.Visible = notice.Text.Length != 0;
    }

    protected override void OnFormClosing(FormClosingEventArgs args)
    {
        if (args.CloseReason == CloseReason.UserClosing && jobs.Any(job => job.IsActive))
        {
            string message = jobs.Any(job => job.State == ScheduleState.Sending)
                ? UiText.Get("关闭会取消等待中的定时。发送中的对话请在 Codex 核对。",
                    "Closing will cancel waiting timers. Check Codex for any message being sent.")
                : UiText.Get("关闭会取消所有等待中的定时。", "Closing will cancel all waiting timers.");
            args.Cancel = MessageBox.Show(this, message, Text, MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK;
        }

        base.OnFormClosing(args);
        if (!args.Cancel)
        {
            ReleaseSleepRequest();
            clock.Dispose();
            titleTimer.Dispose();
            tips.Dispose();
        }
    }

    internal static Label LabelText(string text, float size, Color color, FontStyle style = FontStyle.Regular)
    {
        return new Label
        {
            Text = text, Font = new Font("Microsoft YaHei UI", size, style),
            ForeColor = color, BackColor = Color.Transparent, AutoSize = true, Margin = new Padding(0, 3, 0, 3),
            UseMnemonic = false
        };
    }

    internal static RoundedButton MakeButton(string text, Color color, Color background, Color? surface = null)
    {
        return new RoundedButton(text, color, background, surface ?? Color.White);
    }

    private static NumericUpDown Number(int max, int value, string name)
    {
        return new ZeroWhenEmptyNumericUpDown
        {
            Minimum = 0, Maximum = max, Value = value, Width = 65, TextAlign = HorizontalAlignment.Center,
            AccessibleName = name, Margin = new Padding(0, 0, 7, 0)
        };
    }

    internal static TableLayoutPanel Grid(int columns, Padding padding)
    {
        return new TableLayoutPanel { ColumnCount = columns, BackColor = Color.Transparent, Padding = padding, Margin = Padding.Empty };
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }
}

internal enum ScheduleState { Waiting, Sending, Delivered, Submitted, Queued, Failed, Unconfirmed }

internal sealed class ScheduleRow : RoundedPanel
{
    private static readonly Color RowSurface = Color.FromArgb(249, 245, 255);
    private static readonly Color WaitingBackground = Color.FromArgb(240, 233, 255);
    private static readonly Color WaitingText = Color.FromArgb(86, 55, 148);
    private readonly Label status = ResumeTimerForm.LabelText("", 10.5F, WaitingText, FontStyle.Bold);
    private readonly Label title = ResumeTimerForm.LabelText("", 10.8F, ResumeTimerForm.Ink, FontStyle.Bold);
    private readonly Label detail = ResumeTimerForm.LabelText("", 8.8F, ResumeTimerForm.Muted);
    private readonly Label preview = ResumeTimerForm.LabelText("", 8.8F, ResumeTimerForm.Muted);
    private readonly Button delete = ResumeTimerForm.MakeButton("删除", ResumeTimerForm.Violet, Color.White, RowSurface);
    private readonly RoundedPanel pill = new RoundedPanel(WaitingBackground, 12) { BackColor = RowSurface };
    private readonly ToolTip tips;
    private readonly string label;
    private readonly string codexTitle;
    private UiText stateMessage = "";
    internal readonly ChatTarget Target;
    internal readonly string Message;
    internal DateTimeOffset SendAt { get; private set; }
    internal ScheduleState State { get; private set; }
    internal bool IsActive { get { return State == ScheduleState.Waiting || State == ScheduleState.Sending; } }

    public ScheduleRow(ChatTarget target, string name, string codexTitle, string message, DateTimeOffset sendAt,
        ToolTip tooltips, Action<ScheduleRow> remove)
        : base(RowSurface, 14)
    {
        Target = target;
        SendAt = sendAt;
        tips = tooltips;
        this.codexTitle = (codexTitle ?? "").Trim();
        label = name.Length > 0 ? name : this.codexTitle;
        Message = message;
        Margin = new Padding(0, 0, 5, 9);
        Dock = DockStyle.Top;
        Height = 87;

        var line = ResumeTimerForm.Grid(3, new Padding(11, 6, 9, 6));
        line.Dock = DockStyle.Fill;
        line.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        var labels = ResumeTimerForm.Grid(1, Padding.Empty);
        labels.Dock = DockStyle.Fill;
        labels.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        labels.RowStyles.Add(new RowStyle(SizeType.Percent, 29));
        labels.RowStyles.Add(new RowStyle(SizeType.Percent, 29));
        title.AutoSize = false;
        title.AutoEllipsis = true;
        title.TextAlign = ContentAlignment.BottomLeft;
        title.Dock = DockStyle.Fill;
        title.Margin = new Padding(0, 0, 5, 0);
        detail.AutoSize = false;
        detail.AutoEllipsis = true;
        detail.TextAlign = ContentAlignment.TopLeft;
        detail.Dock = DockStyle.Fill;
        detail.Margin = new Padding(0, 1, 5, 0);
        preview.AutoSize = false;
        preview.AutoEllipsis = true;
        preview.Dock = DockStyle.Fill;
        preview.Margin = new Padding(0, 1, 5, 0);
        labels.Controls.Add(title, 0, 0);
        labels.Controls.Add(detail, 0, 1);
        labels.Controls.Add(preview, 0, 2);
        line.Controls.Add(labels, 0, 0);

        pill.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        pill.Margin = new Padding(0, 0, 8, 0);
        pill.Height = 31;
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleCenter;
        status.AutoSize = false;
        pill.Controls.Add(status);
        line.Controls.Add(pill, 1, 0);

        delete.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        delete.Height = 31;
        delete.Margin = Padding.Empty;
        delete.Click += (sender, args) => remove(this);
        line.Controls.Add(delete, 2, 0);
        Controls.Add(line);

        string time = sendAt.ToLocalTime().ToString("MM-dd HH:mm:ss");
        SetState(ScheduleState.Waiting, new UiText("计划 " + time, "Due " + time));
    }

    public void UpdateCountdown(DateTimeOffset now)
    {
        long seconds = Math.Max(0, (long)Math.Ceiling((SendAt - now).TotalSeconds));
        status.Text = String.Format("{0:00}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
    }

    public void ShowReceipt(DeliveryReceipt receipt)
    {
        switch (receipt.State)
        {
            case DeliveryState.Delivered: SetState(ScheduleState.Delivered, receipt.Detail); break;
            case DeliveryState.Submitted: SetState(ScheduleState.Submitted, receipt.Detail); break;
            case DeliveryState.Queued: SetState(ScheduleState.Queued, receipt.Detail); break;
            case DeliveryState.Failed: SetState(ScheduleState.Failed, receipt.Detail); break;
            default: SetState(ScheduleState.Unconfirmed, receipt.Detail); break;
        }
    }

    public void SetState(ScheduleState state, UiText message)
    {
        State = state;
        stateMessage = message;
        RefreshLanguage();
    }

    public void RefreshLanguage()
    {
        title.Text = label.Length > 0 ? label :
            UiText.Get("对话 ", "Chat ") + Target.Id.Substring(Target.Id.Length - 8);
        string titleTip = codexTitle.Length > 0 && codexTitle != title.Text
            ? title.Text + "\n" + codexTitle : title.Text;
        SetTooltip(title, titleTip + "\n" + Target.Link);
        string text = stateMessage.Text;
        detail.Text = text.Replace("\r", " ").Replace("\n", " ");
        SetTooltip(detail, text);
        string sample = Message.Length <= 300 ? Message : Message.Substring(0, 300) + "…";
        preview.Text = UiText.Get("消息 · ", "Message · ") + sample.Replace("\r", " ").Replace("\n", " ");
        SetTooltip(preview, sample);
        delete.Text = UiText.Get("删除", "Remove");
        delete.AccessibleName = UiText.Get("删除定时 ", "Remove timer for ") + title.Text;
        delete.Enabled = State != ScheduleState.Sending;
        switch (State)
        {
            case ScheduleState.Sending:
                SetBadge(UiText.Get("发送中", "Sending"), Color.FromArgb(223, 237, 253), Color.FromArgb(38, 76, 124));
                break;
            case ScheduleState.Delivered:
                SetBadge(UiText.Get("已送达", "Delivered"), Color.FromArgb(217, 245, 229), Color.FromArgb(23, 91, 60));
                break;
            case ScheduleState.Submitted:
                SetBadge(UiText.Get("已提交", "Submitted"), Color.FromArgb(217, 245, 229), Color.FromArgb(23, 91, 60));
                break;
            case ScheduleState.Queued:
                SetBadge(UiText.Get("已排队", "Queued"), Color.FromArgb(223, 237, 253), Color.FromArgb(38, 76, 124));
                break;
            case ScheduleState.Failed:
                SetBadge(UiText.Get("未提交", "Failed"), Color.FromArgb(255, 226, 234), Color.FromArgb(130, 43, 67));
                break;
            case ScheduleState.Unconfirmed:
                SetBadge(UiText.Get("待核对", "Check chat"), Color.FromArgb(255, 238, 204), Color.FromArgb(105, 67, 19));
                break;
            default:
                UpdateCountdown(DateTimeOffset.UtcNow);
                SetBadge(status.Text, WaitingBackground, WaitingText);
                break;
        }
    }

    private void SetTooltip(Control control, string text)
    {
        if (tips.GetToolTip(control) != text)
            tips.SetToolTip(control, text);
    }

    private void SetBadge(string text, Color background, Color color)
    {
        status.Text = text;
        status.ForeColor = color;
        if (pill.Fill != background)
        {
            pill.Fill = background;
            pill.Invalidate(true);
        }
    }
}

internal class RoundedPanel : Panel
{
    private readonly int radius;
    internal Color Fill;
    internal Color Outline;

    public RoundedPanel(Color color, int corner)
    {
        Fill = color;
        radius = corner;
        BackColor = Color.Transparent;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (Width <= 1 || Height <= 1)
            return;

        var smoothing = e.Graphics.SmoothingMode;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Fill))
        using (var border = MakeOutline(Width, Height, radius))
        {
            e.Graphics.FillPath(brush, border);
            if (!Outline.IsEmpty)
                using (var pen = new Pen(Outline))
                    e.Graphics.DrawPath(pen, border);
        }
        e.Graphics.SmoothingMode = smoothing;
    }

    internal static GraphicsPath MakeOutline(int width, int height, int radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(width - 1, height - 1));
        path.AddArc(0.5F, 0.5F, d, d, 180, 90);
        path.AddArc(width - 0.5F - d, 0.5F, d, d, 270, 90);
        path.AddArc(width - 0.5F - d, height - 0.5F - d, d, d, 0, 90);
        path.AddArc(0.5F, height - 0.5F - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class RoundedButton : Button
{
    private Color fill;
    private bool hovering;
    private bool pressed;

    public RoundedButton(string text, Color textColor, Color background, Color surface)
    {
        UseVisualStyleBackColor = false;
        FlatStyle = FlatStyle.Flat;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = surface;
        UseMnemonic = false;
        Text = text;
        SetColors(textColor, background);
    }

    internal void SetColors(Color textColor, Color background)
    {
        if (ForeColor == textColor && fill == background)
            return;
        ForeColor = textColor;
        fill = background;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1)
            return;

        using (var surface = new SolidBrush(BackColor))
            e.Graphics.FillRectangle(surface, ClientRectangle);

        var fillColor = !Enabled ? Color.FromArgb(235, 229, 246) :
            pressed ? ControlPaint.Dark(fill, 0.12F) :
            hovering && fill != Color.White ? ControlPaint.Dark(fill, 0.05F) :
            hovering ? ResumeTimerForm.Paper : fill;
        var smoothing = e.Graphics.SmoothingMode;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundedPanel.MakeOutline(Width, Height, Height > 32 ? 9 : 7))
        using (var brush = new SolidBrush(fillColor))
            e.Graphics.FillPath(brush, path);
        e.Graphics.SmoothingMode = smoothing;

        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
            Enabled ? ForeColor : ResumeTimerForm.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, fillColor);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovering = true;
        base.OnMouseEnter(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovering = pressed = false;
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        pressed = e.Button == MouseButtons.Left;
        base.OnMouseDown(e);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        pressed = false;
        base.OnMouseUp(e);
        Invalidate();
    }
}

internal sealed class AlarmIllustration : Control
{
    public AlarmIllustration()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Min(Width / 142F, Height / 84F);
        if (scale <= 0)
            return;
        g.TranslateTransform((Width - 142 * scale) / 2, (Height - 84 * scale) / 2);
        g.ScaleTransform(scale, scale);
        Color outline = Color.FromArgb(58, 40, 98);
        Color yellow = Color.FromArgb(255, 212, 126);
        using (var ink = new Pen(outline, 2.8F))
        using (var hands = new Pen(outline, 2.1F))
        using (var accent = new Pen(Color.FromArgb(134, 94, 207), 2.2F))
        {
            ink.StartCap = ink.EndCap = hands.StartCap = hands.EndCap = accent.StartCap = accent.EndCap = LineCap.Round;
            Circle(g, null, Color.FromArgb(208, 190, 249), 19, 71, 105, 12);
            g.DrawLine(ink, 48, 63, 42, 75);
            g.DrawLine(ink, 95, 63, 101, 75);
            g.DrawLine(ink, 71, 14, 71, 21);
            g.DrawLine(ink, 66, 13, 76, 13);
            Circle(g, ink, Color.FromArgb(255, 174, 153), 31, 11, 24, 15);
            Circle(g, ink, Color.FromArgb(255, 174, 153), 88, 11, 24, 15);
            Circle(g, ink, yellow, 40, 17, 63, 58);
            Circle(g, hands, Color.FromArgb(255, 249, 223), 48, 25, 47, 42);
            g.DrawLine(hands, 72, 40, 72, 31);
            g.DrawLine(hands, 72, 40, 79, 36);
            Circle(g, null, outline, 59, 45, 4, 5);
            Circle(g, null, outline, 80, 45, 4, 5);
            Circle(g, null, Color.FromArgb(255, 183, 161), 53, 51, 8, 4);
            Circle(g, null, Color.FromArgb(255, 183, 161), 82, 51, 8, 4);
            g.DrawArc(hands, 67, 47, 10, 8, 12, 156);
            g.DrawLine(accent, 19, 38, 19, 53);
            g.DrawLine(accent, 12, 45, 26, 45);
            g.DrawLine(accent, 122, 27, 122, 39);
            g.DrawLine(accent, 116, 33, 128, 33);
            Circle(g, null, Color.FromArgb(133, 95, 211), 114, 52, 4, 4);
        }
        g.ResetTransform();
    }

    private static void Circle(Graphics g, Pen stroke, Color color, float x, float y, float width, float height)
    {
        using (var brush = new SolidBrush(color))
            g.FillEllipse(brush, x, y, width, height);
        if (stroke != null)
            g.DrawEllipse(stroke, x, y, width, height);
    }
}

internal sealed class ZeroWhenEmptyNumericUpDown : NumericUpDown
{
    protected override void OnTextChanged(EventArgs e)
    {
        if (String.IsNullOrWhiteSpace(Text))
            Value = Minimum;

        base.OnTextChanged(e);
    }
}
