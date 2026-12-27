// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Security.Cryptography;
using System.Text;

using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Settings;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Entities;
using BB84.IPTV.M3U.Editor.Domain.Models;

using Microsoft.Extensions.DependencyInjection;

using Moq;

namespace BB84.IPTV.M3U.Editor.Infrastructure.Tests.Persistence;

/// <summary>
/// Caches logos of a real SQLite catalog and exports a playlist that points at the cached files.
/// </summary>
[TestClass]
public sealed class LogoCachePersistenceTests
{
	private const string LogoUrl = "https://logo.example/ard.png";

	private SqliteTestDatabase _database = default!;
	private ILogoService _sut = default!;
	private IPlaylistService _playlistService = default!;
	private ApplicationSettings _settings = default!;
	private string _directory = default!;
	private readonly Mock<IDownloadService> _downloadServiceMock = new();

	[TestInitialize]
	public async Task InitializeAsync()
	{
		_directory = Directory.CreateTempSubdirectory().FullName;
		_database = SqliteTestDatabase.InMemory(services =>
		{
			services.AddSingleton(CreateDownloadService(_downloadServiceMock));
			services.AddSingleton<ILogoStoreService>(new TestLogoStoreService(_directory));
		});

		await _database.WithRepositoryAsync(r => r.MigrateDatabaseAsync()).ConfigureAwait(false);

		_sut = _database.Services.GetRequiredService<ILogoService>();
		_playlistService = _database.Services.GetRequiredService<IPlaylistService>();
		_settings = _database.Services.GetRequiredService<ApplicationSettings>();

		await _database.WithRepositoryAsync(async repository =>
		{
			await repository.Logos.CreateAsync(new LogoEntity
			{
				Channel = "DasErste.de",
				Url = LogoUrl,
				Format = "PNG",
				Tags = [],
				Width = 512,
				Height = 512
			}).ConfigureAwait(false);

			_ = await repository.CommitChangesAsync().ConfigureAwait(false);
		}).ConfigureAwait(false);
	}

	[TestCleanup]
	public void Cleanup()
	{
		_database.Dispose();
		Directory.Delete(_directory, true);
	}

	[TestMethod]
	public async Task CacheLogosAsyncShouldWriteTheFileAndRememberIt()
	{
		int downloaded = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		LogoCacheStatusResponse status = await _sut.GetStatusAsync(TestContext.CancellationToken).ConfigureAwait(false);
		string? path = await _sut.GetLocalPathAsync("DasErste.de", cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, downloaded);
		Assert.AreEqual(1, status.CachedCount);
		Assert.AreEqual(0, status.MissingCount);
		Assert.IsNotNull(path);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task CacheLogosAsyncShouldBeResumable()
	{
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		int again = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, again, "Nothing is missing, so nothing is downloaded again.");
	}

	[TestMethod]
	public async Task ExportShouldWriteTheCachedFileAsTheLogo()
	{
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
		int id = await CreatePlaylistAsync().ConfigureAwait(false);
		string exportPath = Path.Combine(_directory, "export.m3u");

		_ = await _playlistService.ExportAsync(id, exportPath, TestContext.CancellationToken).ConfigureAwait(false);

		string content = await File.ReadAllTextAsync(exportPath, TestContext.CancellationToken).ConfigureAwait(false);
		string? cachedPath = await _sut.GetLocalPathAsync("DasErste.de", cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
		IPlaylist stored = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!;

		Assert.Contains(cachedPath!, content);
		Assert.DoesNotContain(LogoUrl, content);
		Assert.AreEqual(LogoUrl, stored.Entries.First().Metadata.TvgLogo, "The stored playlist keeps the URL.");
	}

	[TestMethod]
	public async Task ExportShouldWriteARelativePathWhenAsked()
	{
		_settings.Logo.ExportPathStyle = Application.Enumerators.LogoPathStyle.Relative;
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
		int id = await CreatePlaylistAsync().ConfigureAwait(false);
		string exportPath = Path.Combine(_directory, "export.m3u");

		_ = await _playlistService.ExportAsync(id, exportPath, TestContext.CancellationToken).ConfigureAwait(false);

		string content = await File.ReadAllTextAsync(exportPath, TestContext.CancellationToken).ConfigureAwait(false);
		string? cachedPath = await _sut.GetLocalPathAsync("DasErste.de", cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		Assert.Contains(Path.GetRelativePath(_directory, cachedPath!), content);
		Assert.DoesNotContain(_directory, content);
	}

	[TestMethod]
	public async Task ExportShouldKeepTheUrlWhenLocalPathsAreOff()
	{
		_settings.Logo.UseLocalPathsOnExport = false;
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
		int id = await CreatePlaylistAsync().ConfigureAwait(false);
		string exportPath = Path.Combine(_directory, "export.m3u");

		_ = await _playlistService.ExportAsync(id, exportPath, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.Contains(LogoUrl, await File.ReadAllTextAsync(exportPath, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task ClearAsyncShouldDeleteTheFilesAndForgetThem()
	{
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

		int deleted = await _sut.ClearAsync(TestContext.CancellationToken).ConfigureAwait(false);

		LogoCacheStatusResponse status = await _sut.GetStatusAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, deleted);
		Assert.AreEqual(0, status.CachedCount);
		Assert.IsNull(await _sut.GetLocalPathAsync("DasErste.de", cancellationToken: TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task StoreRemoteLogosAsyncShouldDownloadEachUrlOnceAndPointTheEntriesAtTheFile()
	{
		int id = await CreatePlaylistAsync(
			new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl },
			new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl }).ConfigureAwait(false);

		(int stored, int total) = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);

		IPlaylist playlist = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!;
		string expected = Path.Combine(_directory, "custom-logos", "DasErste.de", $"ard-{Hash(LogoUrl)}.png");

		Assert.AreEqual(1, stored);
		Assert.AreEqual(1, total);
		Assert.IsTrue(File.Exists(expected));
		Assert.IsTrue(playlist.Entries.All(entry => entry.Metadata.TvgLogo == expected));
		_downloadServiceMock.Verify(x => x.DownloadAsync(LogoUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
	}

	[TestMethod]
	public async Task StoreRemoteLogosAsyncShouldUseAHashFolderWithoutTvgId()
	{
		int id = await CreatePlaylistAsync(new MetadataModel { TvgLogo = LogoUrl }).ConfigureAwait(false);

		_ = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);

		IPlaylist playlist = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!;
		string folder = Path.GetFileName(Path.GetDirectoryName(playlist.Entries.First().Metadata.TvgLogo))!;

		Assert.AreEqual(12, folder.Length);
		Assert.IsTrue(folder.All(Uri.IsHexDigit));
	}

	[TestMethod]
	public async Task StoreRemoteLogosAsyncShouldKeepTheUrlOfALogoThatFails()
	{
		const string brokenUrl = "https://logo.example/missing.png";
		const string htmlUrl = "https://logo.example/page.png";
		_downloadServiceMock.Setup(x => x.DownloadAsync(brokenUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((LogoDownloadResponse?)null);
		_downloadServiceMock.Setup(x => x.DownloadAsync(htmlUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = "<html></html>"u8.ToArray(), ContentType = "text/html" });
		int id = await CreatePlaylistAsync(
			new MetadataModel { TvgId = "A", TvgLogo = brokenUrl },
			new MetadataModel { TvgId = "B", TvgLogo = htmlUrl },
			new MetadataModel { TvgId = "C", TvgLogo = LogoUrl }).ConfigureAwait(false);

		(int stored, int total) = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);

		List<EntryModel> entries = [.. (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!.Entries];

		Assert.AreEqual(1, stored);
		Assert.AreEqual(3, total);
		Assert.AreEqual(brokenUrl, entries[0].Metadata.TvgLogo);
		Assert.AreEqual(htmlUrl, entries[1].Metadata.TvgLogo);
		Assert.AreNotEqual(LogoUrl, entries[2].Metadata.TvgLogo);
	}

	[TestMethod]
	public async Task CountRemoteLogosToOfferAsyncShouldBeZeroAfterTheUserDeclined()
	{
		int id = await CreatePlaylistAsync(
			new MetadataModel { TvgLogo = LogoUrl },
			new MetadataModel { TvgLogo = "C:/logos/local.png" }).ConfigureAwait(false);

		int before = await _playlistService.CountRemoteLogosToOfferAsync(id, TestContext.CancellationToken).ConfigureAwait(false);
		await _playlistService.DeclineRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);
		int after = await _playlistService.CountRemoteLogosToOfferAsync(id, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, before);
		Assert.AreEqual(0, after);
	}

	[TestMethod]
	public async Task ExportShouldWriteARelativePathForACustomLogoWhenAsked()
	{
		_settings.Logo.ExportPathStyle = Application.Enumerators.LogoPathStyle.Relative;
		int id = await CreatePlaylistAsync(new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl }).ConfigureAwait(false);
		_ = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);
		string exportPath = Path.Combine(_directory, "export.m3u");

		_ = await _playlistService.ExportAsync(id, exportPath, TestContext.CancellationToken).ConfigureAwait(false);

		string content = await File.ReadAllTextAsync(exportPath, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.Contains(Path.Combine("custom-logos", "DasErste.de", $"ard-{Hash(LogoUrl)}.png"), content);
		Assert.DoesNotContain(_directory, content);
	}

	[TestMethod]
	public async Task ClearAndCreateDatabaseShouldKeepTheCustomLogos()
	{
		int id = await CreatePlaylistAsync(new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl }).ConfigureAwait(false);
		_ = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);
		_ = await _sut.CacheLogosAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);
		string customPath = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!.Entries.First().Metadata.TvgLogo!;

		_ = await _sut.ClearAsync(TestContext.CancellationToken).ConfigureAwait(false);
		_ = await _database.Services.GetRequiredService<IDatabaseService>().CreateDatabaseAsync(TestContext.CancellationToken).ConfigureAwait(false);

		IPlaylist playlist = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!;

		Assert.IsTrue(File.Exists(customPath));
		Assert.AreEqual(customPath, playlist.Entries.First().Metadata.TvgLogo);
	}

	[TestMethod]
	public async Task CountCustomLogoUsesAsyncShouldCountTheEntriesThatPointAtTheFile()
	{
		int id = await CreatePlaylistAsync(
			new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl },
			new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl }).ConfigureAwait(false);
		_ = await _playlistService.StoreRemoteLogosAsync(id, TestContext.CancellationToken).ConfigureAwait(false);
		string customPath = (await _playlistService.LoadAsync(id, TestContext.CancellationToken).ConfigureAwait(false))!.Entries.First().Metadata.TvgLogo!;

		int uses = await _sut.CountCustomLogoUsesAsync(customPath, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, uses);
	}

	private static string Hash(string url)
		=> Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..8];

	private async Task<int> CreatePlaylistAsync(params MetadataModel[] entries)
		=> await _playlistService.CreateAsync("Remote", new PlaylistModel(new PlaylistModel(),
		[
			.. entries.Select((metadata, index) => new EntryModel($"Channel {index}", $"https://example.com/{index}.m3u8", metadata: metadata))
		])).ConfigureAwait(false);

	private async Task<int> CreatePlaylistAsync()
		=> await _playlistService.CreateAsync("Mine", new PlaylistModel(new PlaylistModel(),
		[
			new EntryModel("Das Erste", "https://example.com/ard.m3u8", metadata: new MetadataModel { TvgId = "DasErste.de", TvgLogo = LogoUrl })
		])).ConfigureAwait(false);

	private static IDownloadService CreateDownloadService(Mock<IDownloadService> downloadServiceMock)
	{
		downloadServiceMock.Setup(x => x.DownloadAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = [0x89, 0x50, 0x4E, 0x47], ETag = "\"tag\"", ContentType = "image/png" });

		return downloadServiceMock.Object;
	}

	/// <summary>
	/// Keeps the cached files in a temporary directory instead of the application data directory.
	/// </summary>
	private sealed class TestLogoStoreService(string root) : ILogoStoreService
	{
		public async Task<string> SaveAsync(string channel, string fileName, byte[] content, CancellationToken cancellationToken = default)
		{
			string directory = Path.Combine(root, "logos", channel);
			_ = Directory.CreateDirectory(directory);
			string path = Path.Combine(directory, fileName);
			await File.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);

			return path;
		}

		public bool Exists(string? path)
			=> !string.IsNullOrWhiteSpace(path) && File.Exists(path);

		public bool Delete(string? path)
		{
			if (!Exists(path))
				return false;

			File.Delete(path!);

			return true;
		}

		public int Clear(IEnumerable<string?> paths)
			=> paths.Count(Delete);

		public async Task<string> SaveCustomAsync(string folder, string fileName, byte[] content, CancellationToken cancellationToken = default)
		{
			string directory = Path.Combine(CustomRoot, folder);
			_ = Directory.CreateDirectory(directory);
			string path = Path.Combine(directory, fileName);
			await File.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);

			return path;
		}

		public IReadOnlyList<string> GetCustomFiles()
			=> Directory.Exists(CustomRoot) ? Directory.GetFiles(CustomRoot, "*", SearchOption.AllDirectories) : [];

		public bool IsCustom(string? path)
			=> !string.IsNullOrWhiteSpace(path) && Path.GetFullPath(path).StartsWith(CustomRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

		public bool DeleteCustom(string? path)
		{
			if (!Exists(path) || !IsCustom(path))
				return false;

			File.Delete(path!);

			return true;
		}

		private string CustomRoot
			=> Path.Combine(root, "custom-logos");
	}

	public TestContext TestContext { get; set; }
}