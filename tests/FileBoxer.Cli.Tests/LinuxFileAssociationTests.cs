using System.Xml.Linq;
using FileBoxer.Shell;

namespace FileBoxer.Cli.Tests;

public class LinuxFileAssociationTests {
    private readonly List<string> _tools = [];
    private string _folder = "";

    [SetUp]
    public void SetUp() {
        _folder = Directory.CreateTempSubdirectory("fbox-tests-").FullName;
        _tools.Clear();
    }

    [TearDown]
    public void TearDown() {
        Directory.Delete(_folder, true);
    }

    [Test]
    public void Associating_can_be_undone() {
        string data = Path.Combine(_folder, "data");
        string configuration = Path.Combine(_folder, "config");
        LinuxFileAssociation association = new(data, configuration, (name, arguments) => _tools.Add($"{name} {string.Join(' ', arguments)}"));
        Assert.That(association.IsAssociated, Is.False);

        association.Associate("/opt/my \"apps\" 100%/FileBoxer");
        Assert.That(association.IsAssociated);
        string desktop = File.ReadAllText(Path.Combine(data, "applications/fileboxer.desktop"));
        Assert.That(desktop, Does.Contain("""Exec="/opt/my \\"apps\\" 100%%/FileBoxer" %f"""));
        Assert.That(XDocument.Load(Path.Combine(data, "mime/packages/fileboxer.xml")).Root!.Name.LocalName, Is.EqualTo("mime-info"));
        Assert.That(_tools, Has.Some.EqualTo("xdg-mime default fileboxer.desktop application/x-fileboxer-disk"));

        Directory.CreateDirectory(configuration);
        string defaults = Path.Combine(configuration, "mimeapps.list");
        File.WriteAllLines(defaults, ["[Default Applications]", "application/x-fileboxer-disk=fileboxer.desktop", "text/plain=editor.desktop"]);
        association.Dissociate();
        Assert.That(association.IsAssociated, Is.False);
        Assert.That(File.ReadAllLines(defaults), Is.EqualTo(new[] { "[Default Applications]", "text/plain=editor.desktop" }));
        association.Dissociate();
    }
}
