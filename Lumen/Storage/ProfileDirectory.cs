namespace Lumen;

/// <summary>Use the same per-user directory for the process lock, journal and background services.</summary>
public static class ProfileDirectory
{
    public static string Open()
    {
        // On Unix the default overload returns "" for a missing XDG_DATA_HOME.
        // Combining that with a filename would write private data in the launch directory.
        var option = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()
            ? Environment.SpecialFolderOption.None : Environment.SpecialFolderOption.DoNotVerify;
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, option);
        return Prepare(root);
    }

    internal static string Prepare(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new InvalidDataException("Не удалось открыть хранилище Люмена. Данные не перезаписаны.");

        string folder = Path.Combine(Path.GetFullPath(root), "Lumen");
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        else
            Directory.CreateDirectory(folder);
        return folder;
    }
}
