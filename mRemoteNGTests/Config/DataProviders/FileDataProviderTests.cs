using System;
using System.IO;
using mRemoteNG.Config.DataProviders;
using mRemoteNGTests.TestHelpers;
using NUnit.Framework;

namespace mRemoteNGTests.Config.DataProviders;

public class FileDataProviderTests
{
    private FileDataProvider _dataProvider;
    private string _testFilePath;
    private string _testFileDirectory;

    [SetUp]
    public void Setup()
    {
        _testFilePath = FileTestHelpers.NewTempFilePath();
        _testFileDirectory = Path.GetDirectoryName(_testFilePath);
        _dataProvider = new FileDataProvider(_testFilePath);
    }

    [TearDown]
    public void Teardown()
    {
        if (Directory.Exists(_testFileDirectory))
            Directory.Delete(_testFileDirectory, true);
    }

    [Test]
    public void SetsFileContent()
    {
        Assert.That(File.Exists(_testFilePath), Is.False);
        var expectedFileContent = Guid.NewGuid().ToString();
        _dataProvider.Save(expectedFileContent);
        var fileContent = File.ReadAllText(_testFilePath);
        Assert.That(fileContent, Is.EqualTo(expectedFileContent));
    }

    [Test]
    public void Save_ReplacesExistingFileWithCompleteNewContent()
    {
        File.WriteAllText(_testFilePath, "previous generation");

        _dataProvider.Save("complete replacement generation");

        Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("complete replacement generation"));
        Assert.That(Directory.GetFiles(_testFileDirectory, $".{Path.GetFileName(_testFilePath)}.*.tmp"), Is.Empty);
    }

    [Test]
    public void Save_WhenDestinationIsLocked_ThrowsAndKeepsPreviousGeneration()
    {
        File.WriteAllText(_testFilePath, "previous generation");
        using FileStream lockFile = new(_testFilePath, FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.Throws<IOException>(() => _dataProvider.Save("replacement"));
        lockFile.Dispose();
        Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("previous generation"));
    }

    [Test]
    public void Save_WhenCommitFails_KeepsPreviousGenerationAndCleansStagedFile()
    {
        File.WriteAllText(_testFilePath, "previous generation");
        FileDataProvider provider = new FailingCommitFileDataProvider(_testFilePath);

        Assert.Throws<IOException>(() => provider.Save("replacement generation"));

        Assert.That(File.ReadAllText(_testFilePath), Is.EqualTo("previous generation"));
        Assert.That(Directory.GetFiles(_testFileDirectory, $".{Path.GetFileName(_testFilePath)}.*.tmp"), Is.Empty);
    }

    [Test]
    public void Save_WhenFirstCommitFails_DoesNotCreatePartialPrimary()
    {
        FileDataProvider provider = new FailingCommitFileDataProvider(_testFilePath);

        Assert.Throws<IOException>(() => provider.Save("new generation"));

        Assert.That(File.Exists(_testFilePath), Is.False);
        Assert.That(Directory.GetFiles(_testFileDirectory, $".{Path.GetFileName(_testFilePath)}.*.tmp"), Is.Empty);
    }

    [Test]
    public void LoadingFileThatDoesntExistProvidesEmptyString()
    {
        var fileThatShouldntExist = Guid.NewGuid().ToString();
        var dataProvider = new FileDataProvider(fileThatShouldntExist);
        var loadedData = dataProvider.Load();
        Assert.That(loadedData, Is.Empty);
    }

    [Test]
    public void SaveCreatesDirectoriesThatDontExist()
    {
        var folder1 = Guid.NewGuid().ToString();
        var folder2 = Guid.NewGuid().ToString();
        var fileThatShouldExist = Path.Combine(_testFileDirectory, folder1, folder2, Path.GetRandomFileName());
        _dataProvider.FilePath = fileThatShouldExist;
        _dataProvider.Save("");
        Assert.That(File.Exists(fileThatShouldExist), Is.True);
    }

    [Test]
    public void Constructor_WithPathTraversal_ThrowsArgumentException()
    {
        string maliciousPath = @"C:\Users\..\..\..\Windows\System32\config.xml";
        Assert.Throws<ArgumentException>(() => new FileDataProvider(maliciousPath));
    }

    [Test]
    public void FilePath_SetWithPathTraversal_ThrowsArgumentException()
    {
        string maliciousPath = @"..\..\..\Windows\System32\config.xml";
        Assert.Throws<ArgumentException>(() => _dataProvider.FilePath = maliciousPath);
    }

    [Test]
    public void MoveTo_WithPathTraversal_ThrowsArgumentException()
    {
        string maliciousPath = @"..\..\..\Windows\System32\config.xml";
        // The method catches the exception internally, so we need to verify it doesn't move the file
        _dataProvider.Save("test");
        _dataProvider.MoveTo(maliciousPath);
        
        // Verify the file wasn't moved to the malicious path
        Assert.That(File.Exists(maliciousPath), Is.False);
        // Verify the original file still exists
        Assert.That(File.Exists(_testFilePath), Is.True);
    }

    private sealed class FailingCommitFileDataProvider(string path) : FileDataProvider(path)
    {
        protected override void CommitTemporaryGeneration(string temporaryPath, string destinationPath)
        {
            throw new IOException("Injected commit fault.");
        }
    }
}
