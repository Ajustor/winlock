using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Xml;
using System.Xml.Linq;

namespace WinLock.Setup;

/// <summary>Scheduled task that starts WinLock elevated at logon, without a UAC prompt.</summary>
internal static class TaskDefinition
{
    /// <remarks>
    /// Priority 4 is a normal process; the default, 7, is below normal and would delay the keyboard and mouse hooks.
    /// AllowHardTerminate: WinLock ignores requests to close, so « Fin » in the Task Scheduler must not go further and stop the
    /// application with its guardian, which the scheduler keeps in the same job.
    /// </remarks>
    public static string Create(string appPath, string sid)
    {
        var command = SecurityElement.Escape($"\"{appPath}\"");
        var folder = SecurityElement.Escape(Path.GetDirectoryName(appPath));
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Author>WinLock</Author>
                <Description>Démarre WinLock à l'ouverture de session. Pour l'arrêter, utilisez « Quitter » dans son menu.</Description>
              </RegistrationInfo>
              <Principals>
                <Principal id="Author">
                  <UserId>{sid}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <AllowHardTerminate>false</AllowHardTerminate>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <Priority>4</Priority>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
              </Settings>
              <Triggers>
                <LogonTrigger>
                  <UserId>{sid}</UserId>
                </LogonTrigger>
              </Triggers>
              <Actions Context="Author">
                <Exec>
                  <Command>{command}</Command>
                  <WorkingDirectory>{folder}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    /// <summary>Another program may have a task of the same name: ours only starts the installed application.</summary>
    public static bool IsOwn(string xml, string appPath)
    {
        try
        {
            var actions = XDocument.Parse(xml).Root!.Elements().Where(element => element.Name.LocalName == "Actions").Elements().ToList();
            return actions.Count == 1 && actions[0].Name.LocalName == "Exec"
                && actions[0].Elements().Where(element => element.Name.LocalName == "Command").Select(element => element.Value.Trim().Trim('"'))
                    .SequenceEqual([appPath], StringComparer.OrdinalIgnoreCase);
        }
        catch (XmlException)
        {
            return false;
        }
    }
}
