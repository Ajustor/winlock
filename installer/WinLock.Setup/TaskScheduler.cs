using System;
using System.IO;

namespace WinLock.Setup;

/// <summary>Task Scheduler 2.0. It never ends a task: that would stop WinLock and its guardian together.</summary>
internal sealed class TaskScheduler : ITaskStore
{
    private const string TaskName = "WinLock";
    private const int CreateOrUpdate = 6;
    private const int InteractiveToken = 3;

    private readonly dynamic _folder;

    public TaskScheduler()
    {
        // By class identifier: a name could be redirected by the registry of the user.
        dynamic service = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0f87369f-a4e5-4cfc-bd3e-73e6154572dd"), throwOnError: true));
        service.Connect();
        _folder = service.GetFolder(@"\");
    }

    public string? Read()
    {
        try
        {
            return _folder.GetTask(TaskName).Xml;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public void Write(string xml) => _folder.RegisterTask(TaskName, xml, CreateOrUpdate, null, null, InteractiveToken, null);

    public void Delete()
    {
        try
        {
            _folder.DeleteTask(TaskName, 0);
        }
        catch (FileNotFoundException)
        {
            // Already gone.
        }
    }

    public void Start() => _folder.GetTask(TaskName).Run(null);
}
