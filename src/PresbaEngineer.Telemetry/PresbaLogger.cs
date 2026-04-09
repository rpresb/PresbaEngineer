namespace PresbaEngineer.Telemetry;

public static class PresbaLogger
{
    private static readonly bool Enabled = !string.Equals(
        Environment.GetEnvironmentVariable("PRESBA_DEBUG_LOG"),
        "false",
        StringComparison.OrdinalIgnoreCase);

    public static void Info(string component, string message)
    {
        Write("INFO", component, message);
    }

    public static void Warn(string component, string message)
    {
        Write("WARN", component, message);
    }

    public static void Error(string component, string message)
    {
        Write("ERROR", component, message);
    }

    private static void Write(string level, string component, string message)
    {
        if (!Enabled)
        {
            return;
        }

        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{level}] [{component}] {message}");
    }
}