// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Providers;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Providers;
using BB84.IPTV.M3U.Editor.Application.Settings;
using BB84.IPTV.M3U.Editor.Infrastructure.Services;

using Moq;

namespace BB84.IPTV.M3U.Editor.Infrastructure.Tests.Services;

/// <summary>
/// Deletes the cached file of a logo the catalog no longer knows, and refuses everything else.
/// </summary>
[TestClass]
public sealed class LogoStoreServiceTests
{
	private readonly Mock<IPathService> _pathServiceMock = new();
	private readonly LogoStoreService _sut;
	private readonly string _logoDirectory;
	private readonly string _customDirectory;

	public LogoStoreServiceTests()
	{
		_logoDirectory = Path.Combine(Path.GetTempPath(), $"bb84-iptv-logos-{Guid.NewGuid():N}");
		_ = Directory.CreateDirectory(_logoDirectory);

		_customDirectory = _logoDirectory + "-custom";
		_ = Directory.CreateDirectory(_customDirectory);

		_pathServiceMock.SetupGet(x => x.LogoDirectory).Returns(_logoDirectory);
		_pathServiceMock.SetupGet(x => x.CustomLogoDirectory).Returns(_customDirectory);

		// The providers of the application are internal, so the real file system is wired by hand.
		Mock<IFileProvider> fileProviderMock = new();
		fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns((string path) => File.Exists(path));
		fileProviderMock.Setup(x => x.Delete(It.IsAny<string>())).Callback((string path) => File.Delete(path));

		Mock<IPathProvider> pathProviderMock = new();
		pathProviderMock.Setup(x => x.GetFullPath(It.IsAny<string>())).Returns((string path) => Path.GetFullPath(path));
		pathProviderMock.Setup(x => x.GetDirectoryName(It.IsAny<string>())).Returns((string path) => Path.GetDirectoryName(path));

		Mock<IDirectoryProvider> directoryProviderMock = new();
		directoryProviderMock.Setup(x => x.EnumerateFileSystemEntries(It.IsAny<string>())).Returns((string path) => Directory.EnumerateFileSystemEntries(path));
		directoryProviderMock.Setup(x => x.Delete(It.IsAny<string>())).Callback((string path) => Directory.Delete(path));
		directoryProviderMock.Setup(x => x.Exists(It.IsAny<string?>())).Returns((string? path) => Directory.Exists(path));
		directoryProviderMock.Setup(x => x.EnumerateFiles(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SearchOption>()))
			.Returns((string path, string pattern, SearchOption option) => Directory.EnumerateFiles(path, pattern, option));

		Mock<IProviderService> providerServiceMock = new();
		providerServiceMock.SetupGet(x => x.File).Returns(fileProviderMock.Object);
		providerServiceMock.SetupGet(x => x.Path).Returns(pathProviderMock.Object);
		providerServiceMock.SetupGet(x => x.Directory).Returns(directoryProviderMock.Object);

		_sut = new LogoStoreService(_pathServiceMock.Object, providerServiceMock.Object);
	}

	[TestCleanup]
	public void Cleanup()
	{
		if (Directory.Exists(_logoDirectory))
			Directory.Delete(_logoDirectory, true);
		if (Directory.Exists(_customDirectory))
			Directory.Delete(_customDirectory, true);
	}

	[TestMethod]
	public void DeleteShouldRemoveAFileOfTheLogoDirectory()
	{
		string channelDirectory = Path.Combine(_logoDirectory, "DasErste.de");
		_ = Directory.CreateDirectory(channelDirectory);
		string filePath = Path.Combine(channelDirectory, "ard.png");
		File.WriteAllBytes(filePath, [1, 2, 3]);

		bool deleted = _sut.Delete(filePath);

		Assert.IsTrue(deleted);
		Assert.IsFalse(File.Exists(filePath));
	}

	[TestMethod]
	public void DeleteShouldRefuseAFileOutsideTheLogoDirectory()
	{
		string filePath = Path.Combine(Path.GetTempPath(), $"bb84-iptv-other-{Guid.NewGuid():N}.png");
		File.WriteAllBytes(filePath, [1, 2, 3]);

		try
		{
			// A stored path can point into a directory the settings named earlier.
			bool deleted = _sut.Delete(filePath);

			Assert.IsFalse(deleted);
			Assert.IsTrue(File.Exists(filePath));
		}
		finally
		{
			File.Delete(filePath);
		}
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow(" ")]
	public void DeleteShouldDoNothingWithoutAPath(string? path)
		=> Assert.IsFalse(_sut.Delete(path));

	[TestMethod]
	public void DeleteShouldDoNothingWhenTheFileIsAlreadyGone()
		=> Assert.IsFalse(_sut.Delete(Path.Combine(_logoDirectory, "gone.png")));

	[TestMethod]
	public void ClearShouldDeleteOnlyTheKnownFilesAndKeepForeignOnes()
	{
		string channelDirectory = Path.Combine(_logoDirectory, "DasErste.de");
		_ = Directory.CreateDirectory(channelDirectory);
		string logoPath = Path.Combine(channelDirectory, "ard.png");
		File.WriteAllBytes(logoPath, [1, 2, 3]);
		string foreignPath = Path.Combine(_logoDirectory, "holiday.jpg");
		File.WriteAllBytes(foreignPath, [4, 5, 6]);

		int deleted = _sut.Clear([logoPath, null, Path.Combine(_logoDirectory, "gone.png")]);

		Assert.AreEqual(1, deleted);
		Assert.IsFalse(File.Exists(logoPath));
		Assert.IsFalse(Directory.Exists(channelDirectory));
		Assert.IsTrue(File.Exists(foreignPath));
		Assert.IsTrue(Directory.Exists(_logoDirectory));
	}

	[TestMethod]
	public void ClearShouldKeepAChannelFolderThatStillHoldsFiles()
	{
		string channelDirectory = Path.Combine(_logoDirectory, "DasErste.de");
		_ = Directory.CreateDirectory(channelDirectory);
		string logoPath = Path.Combine(channelDirectory, "ard.png");
		File.WriteAllBytes(logoPath, [1, 2, 3]);
		string foreignPath = Path.Combine(channelDirectory, "notes.txt");
		File.WriteAllBytes(foreignPath, [4, 5, 6]);

		int deleted = _sut.Clear([logoPath]);

		Assert.AreEqual(1, deleted);
		Assert.IsTrue(File.Exists(foreignPath));
	}

	[TestMethod]
	public void ClearShouldKeepTheCustomLogos()
	{
		string customPath = WriteCustomLogo("DasErste.de", "das_erste_hd.png");

		int deleted = _sut.Clear([customPath]);

		Assert.AreEqual(0, deleted);
		Assert.IsTrue(File.Exists(customPath));
	}

	[TestMethod]
	public void GetCustomFilesShouldListTheFilesOfTheCustomDirectory()
	{
		string customPath = WriteCustomLogo("DasErste.de", "das_erste_hd.png");

		IReadOnlyList<string> files = _sut.GetCustomFiles();

		Assert.HasCount(1, files);
		Assert.AreEqual(customPath, files[0]);
		Assert.IsTrue(_sut.IsCustom(customPath));
		Assert.IsFalse(_sut.IsCustom(Path.Combine(_logoDirectory, "ard.png")));
	}

	[TestMethod]
	public void DeleteCustomShouldRemoveTheFileAndItsEmptyFolder()
	{
		string customPath = WriteCustomLogo("DasErste.de", "das_erste_hd.png");

		bool deleted = _sut.DeleteCustom(customPath);

		Assert.IsTrue(deleted);
		Assert.IsFalse(File.Exists(customPath));
		Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(customPath)));
		Assert.IsTrue(Directory.Exists(_customDirectory));
	}

	[TestMethod]
	public void DeleteCustomShouldRefuseALogoOfTheCache()
	{
		string filePath = Path.Combine(_logoDirectory, "ard.png");
		File.WriteAllBytes(filePath, [1, 2, 3]);

		Assert.IsFalse(_sut.DeleteCustom(filePath));
		Assert.IsTrue(File.Exists(filePath));
	}

	private string WriteCustomLogo(string folder, string fileName)
	{
		string directory = Path.Combine(_customDirectory, folder);
		_ = Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, fileName);
		File.WriteAllBytes(path, [1, 2, 3]);

		return path;
	}
}
