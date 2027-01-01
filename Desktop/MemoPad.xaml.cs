namespace Lyra;

internal partial class MemoPad : Grid
{
    private readonly DispatcherTimer _save = new(DispatcherPriority.Background)
        { Interval = TimeSpan.FromMilliseconds(450) };
    private bool _dirty;

    public MemoPad()
    {
        InitializeComponent();
        foreach (var label in new FrameworkElement[] { Heading, Date, Editor, Placeholder, Status, Count })
            GlassInk.Attach(label);
        Editor.Text = App.State.MemoText;
        Refresh();
        Status.Text = "仅存于本机";
        _save.Tick += (_, _) => Flush();
        Editor.TextChanged += (_, _) =>
        {
            Refresh();
            App.State.MemoText = Editor.Text;
            _dirty = true;
            Status.Text = "编辑中…";
            _save.Stop();
            _save.Start();
        };
        Editor.LostKeyboardFocus += (_, _) => Flush();
        Editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Flush();
                e.Handled = true;
            }
        };
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); else Flush(); };
        MouseEnter += (_, _) => Date.Text = DateTime.Today.ToString("M 月 d 日");
    }

    private void Refresh()
    {
        Date.Text = DateTime.Today.ToString("M 月 d 日");
        Count.Text = $"{new System.Globalization.StringInfo(Editor.Text).LengthInTextElements} 字";
        Placeholder.Visibility = Editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Flush()
    {
        _save.Stop();
        if (!_dirty) return;
        _dirty = !App.State.Save();
        Status.Text = _dirty ? "保存失败 · Ctrl+S 重试" : "已保存到本机";
    }
}
