using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lyra;

internal enum GlassFinish { Clear, Crystal, Soft }

[JsonSerializable(typeof(Preferences))]
internal partial class LayoutJson : JsonSerializerContext { }

internal sealed class Placement
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Scale { get; set; } = 1;
}

internal sealed class AppGroup
{
    public string Name { get; set; } = "新建文件夹";
    public List<string> Items { get; set; } = [];
}

internal sealed class Preferences
{
    private static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lyra", "widgets.json");

    public Placement Record { get; set; } = new();
    public Placement Shelf { get; set; } = new();
    public Placement Dock { get; set; } = new();
    public GlassFinish Finish { get; set; } = GlassFinish.Clear;
    public int LayoutVersion { get; set; }
    public bool AlwaysOnTop { get; set; }
    public bool LiveGlass { get; set; } = true;
    public TaskbarMaterial Taskbar { get; set; }
    public List<string> DockItems { get; set; } = [Launcher.Edge, Launcher.Explorer];
    public event Action? FinishChanged;
    public event Action? AlwaysOnTopChanged;
    public event Action? LiveGlassChanged;

    public void ChangeLiveGlass(bool value)
    {
        if (LiveGlass == value) return;
        LiveGlass = value;
        LiveGlassChanged?.Invoke();
        Save();
    }

    public void ChangeFinish(GlassFinish finish)
    {
        if (finish == Finish) return;
        Finish = finish;
        FinishChanged?.Invoke();
        Save();
    }

    public void ChangeAlwaysOnTop(bool value)
    {
        if (AlwaysOnTop == value) return;
        AlwaysOnTop = value;
        AlwaysOnTopChanged?.Invoke();
        Save();
    }

    public List<AppGroup> Folders { get; set; } =
    [
        new() { Name = "常用应用", Items = [Launcher.Edge, Launcher.Explorer] }
    ];

    public static Preferences Load()
    {
        try
        {
            if (File.Exists(FileName) && JsonSerializer.Deserialize(File.ReadAllText(FileName), LayoutJson.Default.Preferences) is { } saved &&
                saved.Record != null && saved.Shelf != null && saved.Folders != null &&
                saved.Folders.All(g => g?.Name != null && g.Items != null && g.Items.All(i => !string.IsNullOrWhiteSpace(i))))
            {
                saved.Dock ??= new();
                saved.DockItems ??= [Launcher.Edge, Launcher.Explorer];
                saved.DockItems.RemoveAll(string.IsNullOrWhiteSpace);
                return saved;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this, LayoutJson.Default.Preferences));
            File.Move(FileName + ".tmp", FileName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            App.Notify("未能保存桌面布局，请检查本地应用数据目录的写入权限。");
        }
    }
}
