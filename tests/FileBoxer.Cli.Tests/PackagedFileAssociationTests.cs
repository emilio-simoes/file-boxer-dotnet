using FileBoxer.Shell;

namespace FileBoxer.Cli.Tests;

public class PackagedFileAssociationTests {
    private string _folder = "";

    [SetUp]
    public void SetUp() {
        _folder = Directory.CreateTempSubdirectory("fbox-tests-").FullName;
    }

    [TearDown]
    public void TearDown() {
        Directory.Delete(_folder, true);
    }

    [Test]
    public void The_association_of_an_install_package_cannot_be_changed() {
        File.WriteAllText(Path.Combine(_folder, FileAssociation.PackageMarker), "");
        IFileAssociation association = FileAssociation.Create(_folder);

        Assert.That(association.IsAssociated);
        Assert.That(association.IsSupported, Is.False);
        Assert.That(() => association.Associate("/app"), Throws.TypeOf<PlatformNotSupportedException>());
        Assert.That(association.Dissociate, Throws.TypeOf<PlatformNotSupportedException>());
    }

    [Test]
    public void Without_an_install_package_the_operating_system_decides() {
        Assert.That(FileAssociation.Create(_folder).IsSupported, Is.EqualTo(!OperatingSystem.IsMacOS()));
    }
}
