using System.Xml.Linq;
using Xunit;

namespace WinLock.Architecture.Tests;

// Reads the .csproj files: the compiler drops unused references from the built assemblies.
public class DependencyDirectionTests
{
    [Fact]
    public void DomainHasNoDependency()
    {
        var project = LoadProject("WinLock.Domain");

        Assert.Empty(ProjectReferences(project));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Empty(project.Descendants("Reference"));
        Assert.Empty(project.Descendants("FrameworkReference"));
    }

    [Fact]
    public void ApplicationReferencesOnlyDomain()
    {
        var references = ProjectReferences(LoadProject("WinLock.Application"));

        Assert.Equal(["WinLock.Domain"], references);
    }

    [Fact]
    public void InfrastructureDoesNotReferenceExecutables()
    {
        var references = ProjectReferences(LoadProject("WinLock.Infrastructure"));

        Assert.DoesNotContain("WinLock.App", references);
        Assert.DoesNotContain("WinLock.Guardian", references);
    }

    [Fact]
    public void TheApplicationIsBuiltWithItsGuardianWhichDoesNotKnowIt()
    {
        // The reference copies the guardian next to the application, the only place where it is looked for.
        Assert.Contains("WinLock.Guardian", ProjectReferences(LoadProject("WinLock.App")));
        Assert.DoesNotContain("WinLock.App", ProjectReferences(LoadProject("WinLock.Guardian")));
    }

    [Theory]
    [InlineData("WinLock.Domain")]
    [InlineData("WinLock.Application")]
    public void CoreProjectsTargetPlainNet(string projectName)
    {
        var project = LoadProject(projectName);

        Assert.Equal("net10.0", Assert.Single(project.Descendants("TargetFramework")).Value);
        Assert.Empty(project.Descendants("TargetFrameworks"));
    }

    private static string[] ProjectReferences(XDocument project) =>
        [.. project.Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value))];

    private static XDocument LoadProject(string name) =>
        XDocument.Load(Path.Combine(FindRoot(), "src", name, $"{name}.csproj"));

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinLock.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("WinLock.slnx not found.");
    }
}
