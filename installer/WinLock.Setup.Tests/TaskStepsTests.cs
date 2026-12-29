using System;
using Xunit;

namespace WinLock.Setup.Tests;

public class TaskStepsTests
{
    private const string AppPath = @"C:\Program Files\WinLock\WinLock.App.exe";
    private const string Foreign = @"<Task><Actions><Exec><Command>C:\other.exe</Command></Exec></Actions></Task>";
    private static readonly string Previous = TaskDefinition.Create(AppPath, "S-1-5-21-1-2-3-1001");
    private static readonly string New = TaskDefinition.Create(AppPath, "S-1-5-21-1-2-3-1002");

    private readonly FakeStore _store = new();
    private readonly FakeBackup _backup = new();

    private TaskSteps Steps => new(_store, _backup, AppPath);

    [Fact]
    public void FirstInstallationThenRollbackLeavesNoTask()
    {
        Steps.Register("S-1-5-21-1-2-3-1002");
        Assert.Equal(New, _store.Xml);

        Steps.Restore();
        Assert.Null(_store.Xml);
        Assert.False(_backup.IsSaved);
    }

    [Fact]
    public void UpdateThenRollbackGivesThePreviousTaskBack()
    {
        _store.Xml = Previous;

        Steps.Register("S-1-5-21-1-2-3-1002");
        Assert.Equal(New, _store.Xml);

        Steps.Restore();
        Assert.Equal(Previous, _store.Xml);
    }

    [Fact]
    public void FailedRegistrationIsRolledBack()
    {
        _store.Xml = Previous;
        _store.WriteFailure = new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => Steps.Register("S-1-5-21-1-2-3-1002"));

        _store.WriteFailure = null;
        Steps.Restore();
        Assert.Equal(Previous, _store.Xml);
    }

    [Fact]
    public void RemovalThenRollbackGivesTheTaskBack()
    {
        _store.Xml = Previous;

        Steps.Remove();
        Assert.Null(_store.Xml);

        Steps.Restore();
        Assert.Equal(Previous, _store.Xml);
    }

    [Fact]
    public void RollbackBeforeTheStepsChangesNothing()
    {
        _store.Xml = Previous;
        Steps.Restore();
        Assert.Equal(Previous, _store.Xml);
    }

    [Fact]
    public void SuccessForgetsTheBackup()
    {
        Steps.Register("S-1-5-21-1-2-3-1002");
        Steps.Forget();
        Steps.Restore();
        Assert.Equal(New, _store.Xml);
    }

    [Fact]
    public void RemovalWithoutATaskIgnoresTheBackupOfAnInterruptedRun()
    {
        _backup.Save(Previous);
        Steps.Remove();
        Steps.Restore();
        Assert.Null(_store.Xml);
    }

    [Fact]
    public void TheTaskOfAnotherProgramIsNeverChanged()
    {
        _store.Xml = Foreign;

        Refusals.Expect(ExitCode.ForeignTask, Steps.CheckName);
        Refusals.Expect(ExitCode.ForeignTask, () => Steps.Register("S-1-5-21-1-2-3-1002"));
        Steps.Remove();
        Steps.Restore();
        _backup.Save(null);
        Steps.Restore();
        _backup.Save(Previous);
        Steps.Restore();
        Assert.Equal(Foreign, _store.Xml);
    }

    [Fact]
    public void ABackupThatIsNotOursIsNotRestored()
    {
        _store.Xml = New;
        _backup.Save(Foreign);
        Steps.Restore();
        Assert.Equal(New, _store.Xml);
    }

    private sealed class FakeStore : ITaskStore
    {
        public string? Xml { get; set; }
        public Exception? WriteFailure { get; set; }
        public string? Read() => Xml;
        public void Write(string xml) => Xml = WriteFailure is null ? xml : throw WriteFailure;
        public void Delete() => Xml = null;
    }

    private sealed class FakeBackup : ITaskBackup
    {
        private string? _xml;
        public bool IsSaved { get; private set; }
        public void Save(string? xml) => (IsSaved, _xml) = (true, xml);

        public bool TryLoad(out string? xml)
        {
            xml = _xml;
            return IsSaved;
        }

        public void Clear() => (IsSaved, _xml) = (false, null);
    }
}
