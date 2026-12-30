namespace SqlWorkbench.Workspace;

internal static class AtomicFile
{
    public static void WithWriterLock(string name, Action write)
    {
        string mutexName = OperatingSystem.IsWindows() ? $@"Local\{name}" : name;
        using var mutex = new Mutex(false, mutexName);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2)))
            {
                throw new IOException($"Timed out waiting for {name}.");
            }
        }
        catch (AbandonedMutexException)
        {
        }

        try
        {
            write();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public static string? ReadText(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public static void WriteText(string destination, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, text);
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
