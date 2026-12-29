using System;

namespace WinLock.Setup;

/// <summary>The task named WinLock in the Task Scheduler.</summary>
internal interface ITaskStore
{
    /// <summary>XML of the task, or null.</summary>
    string? Read();
    void Write(string xml);
    void Delete();
}

/// <summary>What the rollback needs, kept where only an administrator can write.</summary>
internal interface ITaskBackup
{
    /// <param name="xml">Null: there was no task.</param>
    void Save(string? xml);
    bool TryLoad(out string? xml);
    void Clear();
}

/// <summary>Elevated steps. A task that is not ours is never changed nor removed.</summary>
internal sealed class TaskSteps(ITaskStore store, ITaskBackup backup, string appPath)
{
    public void CheckName()
    {
        if (store.Read() is { } xml && !IsOwn(xml))
        {
            throw new RefusalException(
                ExitCode.ForeignTask,
                "Une autre tâche planifiée s'appelle déjà « WinLock »",
                "Elle n'appartient pas à WinLock. Ouvrez le Planificateur de tâches, renommez-la ou supprimez-la, puis choisissez « Réessayer ».");
        }
    }

    public void Register(string sid)
    {
        CheckName();
        backup.Save(store.Read());
        store.Write(TaskDefinition.Create(appPath, sid));
    }

    public void Remove()
    {
        var xml = store.Read();
        if (xml is null || !IsOwn(xml))
        {
            backup.Clear();
            return;
        }

        backup.Save(xml);
        store.Delete();
    }

    /// <summary>Rollback of the two steps above. Does nothing if they had not started.</summary>
    public void Restore()
    {
        if (!backup.TryLoad(out var previous))
        {
            return;
        }

        var isFree = store.Read() is not { } current || IsOwn(current);
        if (isFree && previous is not null && IsOwn(previous))
        {
            store.Write(previous);
        }
        else if (isFree && previous is null)
        {
            store.Delete();
        }

        backup.Clear();
    }

    /// <summary>The installation or the removal succeeded.</summary>
    public void Forget() => backup.Clear();

    private bool IsOwn(string xml) => TaskDefinition.IsOwn(xml, appPath);
}
