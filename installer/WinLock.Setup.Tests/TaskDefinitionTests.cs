using System;
using Xunit;

namespace WinLock.Setup.Tests;

public class TaskDefinitionTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";

    // Holds a character to escape.
    private const string AppPath = @"C:\Program Files\R&D\WinLock.App.exe";

    /// <summary>As understood by Windows, without registering anything.</summary>
    [Fact]
    public void WindowsReadsTheExpectedTask()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        var task = service.NewTask(0);
        task.XmlText = TaskDefinition.Create(AppPath, Sid);

        var settings = task.Settings;
        Assert.False((bool)settings.AllowHardTerminate);
        Assert.False((bool)settings.DisallowStartIfOnBatteries);
        Assert.False((bool)settings.StopIfGoingOnBatteries);
        Assert.Equal("PT0S", (string)settings.ExecutionTimeLimit);
        Assert.Equal(2, (int)settings.MultipleInstances);
        Assert.Equal(4, (int)settings.Priority);
        Assert.False((bool)settings.RunOnlyIfIdle);
        Assert.False((bool)settings.IdleSettings.StopOnIdleEnd);
        Assert.False((bool)settings.RunOnlyIfNetworkAvailable);
        Assert.True((bool)settings.Enabled);

        Assert.Equal(Sid, (string)task.Principal.UserId);
        Assert.Equal(3, (int)task.Principal.LogonType); // InteractiveToken
        Assert.Equal(1, (int)task.Principal.RunLevel); // Highest

        Assert.Equal(1, (int)task.Triggers.Count);
        Assert.Equal(9, (int)task.Triggers.Item(1).Type); // Logon
        Assert.Equal(Sid, (string)task.Triggers.Item(1).UserId);

        Assert.Equal(1, (int)task.Actions.Count);
        Assert.Equal($"\"{AppPath}\"", (string)task.Actions.Item(1).Path);
        Assert.Equal(@"C:\Program Files\R&D", (string)task.Actions.Item(1).WorkingDirectory);
    }

    [Fact]
    public void RecognizesItsOwnTask()
    {
        var xml = TaskDefinition.Create(AppPath, Sid);

        Assert.True(TaskDefinition.IsOwn(xml, AppPath));
        Assert.True(TaskDefinition.IsOwn(xml, AppPath.ToUpperInvariant()));
        Assert.False(TaskDefinition.IsOwn(xml, @"C:\Program Files\WinLock\WinLock.App.exe"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<Task />")]
    [InlineData("<Task><Actions /></Task>")]
    [InlineData(@"<Task><Actions><Exec><Command>C:\other.exe</Command></Exec></Actions></Task>")]
    [InlineData(@"<Task><Actions><ComHandler><Command>C:\a.exe</Command></ComHandler></Actions></Task>")]
    [InlineData(@"<Task><Actions><Exec><Command>C:\a.exe</Command></Exec><Exec><Command>C:\b.exe</Command></Exec></Actions></Task>")]
    public void DoesNotClaimAnotherTask(string xml) => Assert.False(TaskDefinition.IsOwn(xml, @"C:\a.exe"));
}
