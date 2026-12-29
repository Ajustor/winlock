using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace WinLock.Spike;

/// <summary>Journal vidé à chaque ligne. Jamais d'identité de touche, de texte saisi ni de titre de fenêtre.</summary>
internal sealed class SpikeLog : IDisposable
{
    private readonly Lock _gate = new();
    private readonly StreamWriter _writer;
    private readonly long _start = Stopwatch.GetTimestamp();

    public SpikeLog()
    {
        var directory = Path.Combine(Path.GetTempPath(), "WinLock.Spike");
        Directory.CreateDirectory(directory);
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"spike-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log");
        FilePath = Path.Combine(directory, name);
        _writer = new StreamWriter(FilePath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
        {
            AutoFlush = true,
        };
    }

    public string FilePath { get; }

    public void Write(string message)
    {
        lock (_gate)
        {
            WriteLine(message);
        }
    }

    /// <summary>Journal et terminal. À réserver aux moments où rien n'est verrouillé : un terminal peut bloquer.</summary>
    public void Print(string message)
    {
        Write(message);
        Console.WriteLine(message);
    }

    /// <summary>Pour l'arrêt sur erreur : n'attend pas un verrou détenu ailleurs et n'échoue jamais.</summary>
    public void TryWrite(string message)
    {
        if (!_gate.TryEnter(200))
        {
            return;
        }

        try
        {
            WriteLine(message);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // Le process s'arrête juste après : il n'y a plus personne à prévenir.
        }
        finally
        {
            _gate.Exit();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer.Dispose();
        }
    }

    private void WriteLine(string message) => _writer.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"{DateTime.Now:HH:mm:ss.fff} +{Stopwatch.GetElapsedTime(_start).TotalSeconds,7:F3}s  {message}"));
}
