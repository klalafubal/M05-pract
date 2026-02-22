using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

public enum LogLevel { INFO = 0, WARNING = 1, ERROR = 2 }

public class LoggerConfig
{
    public string LogFilePath { get; set; } = "log.txt";
    public LogLevel MinLevel { get; set; } = LogLevel.INFO;
}

public class Logger
{
    private LoggerConfig config;
    private static Logger instance;
    private static readonly object syncRoot = new object();
    private static readonly object fileLock = new object(); //для потокобезопасной записи

    private Logger()
    {
        LoadConfiguration("config.json");
    }

    public static Logger GetInstance()
    {
        if (instance == null)
        {
            lock (syncRoot)
            {
                if (instance == null)
                    instance = new Logger();
            }
        }
        return instance;
    }

    public void Log(string message, LogLevel level)
    {
        if (level >= config.MinLevel)
        {
            //форматируем строку
            string logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";

            Console.WriteLine(logEntry);

            //блокируем другие потоки
            lock (fileLock)
            {
                File.AppendAllText(config.LogFilePath, logEntry + Environment.NewLine);
            }
        }
    }

    public void SetLogLevel(LogLevel level)
    {
        config.MinLevel = level;
        Console.WriteLine($"[SYSTEM] Уровень логирования изменен на: {level}");
    }

    private void LoadConfiguration(string JConfigPath)
    {
        try
        {
            if (File.Exists(JConfigPath))
            {
                string json = File.ReadAllText(JConfigPath);
                config = JsonSerializer.Deserialize<LoggerConfig>(json) ?? new LoggerConfig();
            }
            else
            {
                config = new LoggerConfig();
                File.WriteAllText(JConfigPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка загрузки конфига: {ex.Message}");
            config = new LoggerConfig();
        }
    }
}

public class LogEntry
{
    public DateTime Timestamp { get; set; }
    public LogLevel Level { get; set; }
    public string Message { get; set; }

    public override string ToString() => $"[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{Level}] {Message}";
}

public class LogReader
{
    public List<LogEntry> ReadLogs(string filePath)
    {
        var logs = new List<LogEntry>();

        if (!File.Exists(filePath))
            return logs;

        string[] lines = File.ReadAllLines(filePath);
        foreach (var line in lines)
        {
            try
            {
                int endOfDate = line.IndexOf(']');
                int endOfLevel = line.IndexOf(']', endOfDate + 1);

                if (endOfDate == -1 || endOfLevel == -1) continue;

                string dateStr = line.Substring(1, endOfDate - 1);
                string levelStr = line.Substring(endOfDate + 3, endOfLevel - endOfDate - 3);
                string message = line.Substring(endOfLevel + 2).Trim();

                logs.Add(new LogEntry
                {
                    Timestamp = DateTime.ParseExact(dateStr, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    Level = Enum.Parse<LogLevel>(levelStr),
                    Message = message
                });
            }
            catch
            {
                //игнор всех этих других
            }
        }
        return logs;
    }

    public List<LogEntry> FilterLogs(List<LogEntry> logs,
        LogLevel? minLevel = null,
        DateTime? startTime = null,
        DateTime? endTime = null)
    {
        var query = logs.AsQueryable();

        if (minLevel.HasValue)
            query = query.Where(l => l.Level >= minLevel.Value);

        if (startTime.HasValue)
            query = query.Where(l => l.Timestamp >= startTime.Value);

        if (endTime.HasValue)
            query = query.Where(l => l.Timestamp <= endTime.Value);

        return query.ToList();
    }
}

class Program
{
    static void Main()
    {
        //удаление
        if (File.Exists("log.txt")) File.Delete("log.txt");

        var logger = Logger.GetInstance();
        var threads = new List<Thread>();

        for (int i = 0; i < 5; i++)
        {
            int threadId = i;

            var t = new Thread(() =>
            {
                for (int j = 0; j < 10; j++)
                {
                    logger.Log($"Поток {threadId} работает. Итерация {j}", LogLevel.INFO);
                    logger.Log($"Поток {threadId} предупреждает. Итерация {j}", LogLevel.WARNING);
                    logger.Log($"Поток {threadId} выдал ошибку. Итерация {j}", LogLevel.ERROR);
                }
            });

            threads.Add(t);
            t.Start();
        }

        foreach (var t in threads)
            t.Join();

        Console.WriteLine("\n--- Логирование завершено. Чтение файла ---\n");

        var reader = new LogReader();
        var logs = reader.ReadLogs("log.txt");
        var onlyErrors = reader.FilterLogs(logs, minLevel: LogLevel.ERROR);

        Console.WriteLine("Только ошибки:");
        foreach (var log in onlyErrors)
            Console.WriteLine(log);

        Console.ReadLine();
    }
}