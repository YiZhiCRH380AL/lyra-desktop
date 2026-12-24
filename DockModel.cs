using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Lyra;

internal enum Material { Acrylic, Liquid, Clear, Graphite }
internal enum Change { Layout, Appearance, Visibility }
internal enum DropZone { Before, Inside, After }

internal sealed class Entry
{
    public string Name { get; set; } = "";
    public string? Target { get; set; }
    public List<Entry> Children { get; set; } = [];
    [JsonIgnore] public bool IsFolder => Target is null;
    public static Entry App(string path) => new() { Name = Path.GetFileNameWithoutExtension(path), Target = path };
}

internal sealed class Preferences
{
    public Material Surface { get; set; } = Material.Acrylic;
    public int Size { get; set; } = 52;
    public int Zoom { get; set; } = 130;
    public int Gap { get; set; } = 12;
    public bool ReduceMotion { get; set; }
    public bool Enabled { get; set; }
    public List<Entry> Items { get; set; } = [];

    public static Preferences Initial()
    {
        var prefs = new Preferences();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var system = Environment.SystemDirectory;
        foreach (var (name, path) in new[] {
            ("文件资源管理器", Path.Combine(windows, "explorer.exe")),
            ("记事本", Path.Combine(system, "notepad.exe")),
            ("计算器", Path.Combine(system, "calc.exe")),
            ("画图", Path.Combine(system, "mspaint.exe")),
            ("任务管理器", Path.Combine(system, "Taskmgr.exe"))
        })
            if (File.Exists(path)) prefs.Items.Add(new Entry { Name = name, Target = path });
        return prefs;
    }
}

internal sealed class DockModel
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lyra");
    private static readonly string ConfigFile = Path.Combine(DirectoryPath, "dock.json");
    private static readonly JsonSerializerOptions Json = new() {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() }
    };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _dirty;
    private bool _warned;
    public Preferences State { get; }
    public event Action<Change>? Changed;

    public DockModel()
    {
        _save.Tick += (_, _) => Flush();
        try
        {
            if (File.Exists(ConfigFile))
            {
                var saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(ConfigFile), Json);
                if (saved?.Items is null || saved.Items.Any(i => !Valid(i) ||
                    i.Children.Any(child => !Valid(child) || child.IsFolder)))
                    throw new JsonException();
                saved.Size = Math.Clamp(saved.Size, 36, 72);
                saved.Zoom = Math.Clamp(saved.Zoom, 100, 155);
                saved.Gap = Math.Clamp(saved.Gap, 0, 56);
                if (!Enum.IsDefined(saved.Surface)) saved.Surface = Material.Acrylic;
                State = saved;
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            try { File.Copy(ConfigFile, ConfigFile + $".{DateTime.Now:yyyyMMddHHmmss}.bak"); }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                Warn("无法备份原配置，请检查本地目录的写入权限。此次更改仅在本次运行有效。");
                _readOnly = true;
            }
            if (!_readOnly) Warn("配置读取失败，原文件已备份到 Lyra 配置目录。将使用默认布局。");
        }
        State = Preferences.Initial();
    }

    private readonly bool _readOnly;
    private static bool Valid(Entry? e) => e is { Children: not null } &&
        !string.IsNullOrWhiteSpace(e.Name) &&
        (e.IsFolder || (e.Children.Count == 0 && Accepts(e.Target!)));

    public static bool Accepts(string path) => Path.IsPathFullyQualified(path) &&
        Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".appref-ms";
    public bool Motion => !State.ReduceMotion && SystemParameters.ClientAreaAnimation &&
        RenderCapability.Tier > 0;

    public void Notify(Change change)
    {
        if (!_readOnly)
        {
            _dirty = true;
            _save.Stop();
            _save.Start();
        }
        if (change == Change.Layout) ShellIcons.Prune(State.Items);
        Changed?.Invoke(change);
    }

    public void Flush()
    {
        _save.Stop();
        if (!_dirty) return;
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(ConfigFile + ".tmp", JsonSerializer.Serialize(State, Json));
            File.Move(ConfigFile + ".tmp", ConfigFile, overwrite: true);
            _dirty = _warned = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_warned)
            {
                _warned = true;
                Warn("无法保存 Dock 配置。\n" + ex.Message);
            }
        }
    }

    public void SetVisible(bool value)
    {
        if (State.Enabled == value) return;
        State.Enabled = value;
        Notify(Change.Visibility);
    }

    public void Pick(Window owner, Entry? folder = null)
    {
        var picker = new OpenFileDialog {
            Title = "添加应用或快捷方式", Filter = "应用与快捷方式|*.exe;*.lnk;*.appref-ms",
            DereferenceLinks = false, Multiselect = true, CheckFileExists = true
        };
        if (picker.ShowDialog(owner) == true) Add(picker.FileNames, folder);
    }

    public void Add(IEnumerable<string> paths, Entry? folder = null)
    {
        var current = State.Items.Concat(State.Items.SelectMany(e => e.Children))
            .Select(e => e.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var incoming = paths.Where(p => Accepts(p) && File.Exists(p) && current.Add(p))
            .Select(Entry.App).ToArray();
        if (incoming.Length == 0)
        {
            Warn("请选择尚未添加的应用程序或快捷方式（.exe、.lnk、.appref-ms）。");
            return;
        }
        (folder?.Children ?? State.Items).AddRange(incoming);
        Notify(Change.Layout);
    }

    public void NewFolder(string name)
    {
        State.Items.Add(new Entry { Name = name });
        Notify(Change.Layout);
    }

    public Entry? Parent(Entry item) => State.Items.Find(f => f.Children.Contains(item));

    // One level of folders. Only the central drop zone is allowed to group icons.
    public void Move(Entry source, Entry target, DropZone zone)
    {
        if (source == target) return;
        var destination = Parent(target)?.Children ?? State.Items;
        var origin = Parent(source)?.Children ?? State.Items;
        if (!origin.Contains(source) || !destination.Contains(target)) return;
        if (source.IsFolder && destination != State.Items) return;
        if (zone == DropZone.Inside && destination == State.Items && !source.IsFolder)
        {
            origin.Remove(source);
            if (target.IsFolder) target.Children.Add(source);
            else destination[destination.IndexOf(target)] =
                new Entry { Name = "新建文件夹", Children = [target, source] };
        }
        else
        {
            origin.Remove(source);
            destination.Insert(destination.IndexOf(target) + (zone == DropZone.After ? 1 : 0), source);
        }
        Notify(Change.Layout);
    }

    public void Extract(Entry item)
    {
        if (Parent(item) is not { } parent) return;
        parent.Children.Remove(item);
        State.Items.Insert(State.Items.IndexOf(parent) + 1, item);
        Notify(Change.Layout);
    }

    public void Remove(Entry item)
    {
        if (item.IsFolder)
        {
            State.Items.InsertRange(State.Items.IndexOf(item), item.Children);
            item.Children.Clear();
        }
        (Parent(item)?.Children ?? State.Items).Remove(item);
        Notify(Change.Layout);
    }

    public static bool Launch(Entry entry)
    {
        if (entry.Target is not string path || !Accepts(path)) return false;
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException("原路径已失效，请移除图标后重新添加。", path);
            using var launched = Process.Start(new ProcessStartInfo(path) {
                UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)!
            });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            Warn($"无法启动「{entry.Name}」\n{ex.Message}");
            return false;
        }
    }

    private static void Warn(string message) =>
        MessageBox.Show(message, "Lyra", MessageBoxButton.OK, MessageBoxImage.Warning);
}
