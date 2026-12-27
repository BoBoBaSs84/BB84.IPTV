// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Providers;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Settings;
using BB84.IPTV.M3U.Editor.Services;

using Microsoft.Extensions.Logging.Abstractions;

using Moq;

namespace BB84.IPTV.M3U.Editor.Tests.Services;

[TestClass]
public sealed class LogoImageServiceTests
{
	private readonly Mock<ILogoService> _logoServiceMock = new();
	private readonly Mock<IEventService> _eventServiceMock = new();
	private readonly Mock<IProviderService> _providerServiceMock = new();
	private readonly Mock<IFileProvider> _fileProviderMock = new();
	private readonly Mock<IPathProvider> _pathProviderMock = new();
	private readonly Mock<IDownloadService> _downloadServiceMock = new();
	private readonly ApplicationSettings _settings = new();

	public LogoImageServiceTests()
	{
		// Every path is taken as a cached file, so the cache is filled without touching the disk.
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(true);
		_pathProviderMock.Setup(x => x.GetExtension(It.IsAny<string>())).Returns(".png");

		_providerServiceMock.SetupGet(x => x.File).Returns(_fileProviderMock.Object);
		_providerServiceMock.SetupGet(x => x.Path).Returns(_pathProviderMock.Object);

		_logoServiceMock.Setup(x => x.GetPathsByUrlAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Dictionary<string, string>());
	}

	[TestMethod]
	public void GetImageShouldKeepAtMostTheCapacityOfImages()
	{
		using LogoImageService sut = CreateService();

		for (int index = 0; index < LogoImageService.CacheCapacity + 50; index++)
			_ = sut.GetImage($"logo-{index}.png");

		Assert.AreEqual(LogoImageService.CacheCapacity, sut.CachedImageCount);
	}

	[TestMethod]
	public void GetImageShouldCacheOnePathOnce()
	{
		using LogoImageService sut = CreateService();

		_ = sut.GetImage("logo.png");
		_ = sut.GetImage("logo.png");

		Assert.AreEqual(1, sut.CachedImageCount);
	}

	[TestMethod]
	public void GetImageShouldNotCacheALogoThatIsNotThere()
	{
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);

		using LogoImageService sut = CreateService();

		Assert.IsNull(sut.GetImage("logo.png"));
		Assert.AreEqual(0, sut.CachedImageCount);
	}

	[TestMethod]
	public void GetImageShouldReturnNothingWithoutALogo()
	{
		using LogoImageService sut = CreateService();

		Assert.IsNull(sut.GetImage(null));
		Assert.IsNull(sut.GetImage(string.Empty));
		Assert.IsNull(sut.GetImage(" "));
		Assert.AreEqual(0, sut.CachedImageCount);
	}

	[TestMethod]
	public async Task RefreshShouldForgetTheLoadedImages()
	{
		using LogoImageService sut = CreateService();

		_ = sut.GetImage("logo.png");
		Assert.AreEqual(1, sut.CachedImageCount);

		await sut.RefreshAsync().ConfigureAwait(false);

		Assert.AreEqual(0, sut.CachedImageCount);
	}

	[TestMethod]
	public void DisposeShouldStopListeningToTheCacheAndForgetTheImages()
	{
		Mock<IDisposable> subscriptionMock = new();
		_eventServiceMock.Setup(x => x.Subscribe(It.IsAny<Action<LogoCacheChangedEvent>>())).Returns(subscriptionMock.Object);
		LogoImageService sut = CreateService();

		_ = sut.GetImage("logo.png");

		sut.Dispose();

		Assert.AreEqual(0, sut.CachedImageCount);
		subscriptionMock.Verify(x => x.Dispose(), Times.Once);
	}

	[TestMethod]
	public async Task GetImageAsyncShouldDownloadARemoteLogoOnceAndRememberIt()
	{
		const string url = "https://example.com/logo.png";
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);
		// Content that is no image: the logo stays without an image and is not asked for again.
		_downloadServiceMock.Setup(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = [1, 2, 3], ContentType = "image/png" });

		using LogoImageService sut = CreateService();

		Assert.IsNull(await sut.GetImageAsync(url).ConfigureAwait(false));
		Assert.IsNull(await sut.GetImageAsync(url).ConfigureAwait(false));

		Assert.AreEqual(1, sut.CachedImageCount);
		_downloadServiceMock.Verify(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[TestMethod]
	public async Task GetImageAsyncShouldDownloadALogoOnceThatSeveralRowsAskForAtOnce()
	{
		const string url = "https://example.com/logo.png";
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);
		TaskCompletionSource<LogoDownloadResponse?> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_downloadServiceMock.Setup(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()))
			.Returns(response.Task);

		using LogoImageService sut = CreateService();

		Task<Avalonia.Media.IImage?> first = sut.GetImageAsync(url);
		Task<Avalonia.Media.IImage?> second = sut.GetImageAsync(url);
		response.SetResult(null);

		Assert.IsNull(await first.ConfigureAwait(false));
		Assert.IsNull(await second.ConfigureAwait(false));
		_downloadServiceMock.Verify(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[TestMethod]
	public async Task GetImageAsyncShouldDownloadAgainAfterARefresh()
	{
		const string url = "https://example.com/logo.png";
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);
		// Completes at once, so no finished download may be left behind to answer after the refresh.
		_downloadServiceMock.Setup(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()))
			.ReturnsAsync((LogoDownloadResponse?)null);

		using LogoImageService sut = CreateService();

		_ = await sut.GetImageAsync(url).ConfigureAwait(false);
		await sut.RefreshAsync().ConfigureAwait(false);
		_ = await sut.GetImageAsync(url).ConfigureAwait(false);

		_downloadServiceMock.Verify(x => x.DownloadAsync(url, null, It.IsAny<CancellationToken>()), Times.Exactly(2));
	}

	[TestMethod]
	public async Task GetImageAsyncShouldNotDownloadWhenRemoteLogosAreOff()
	{
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);
		_settings.Logo.LoadRemoteLogos = false;

		using LogoImageService sut = CreateService();

		Assert.IsNull(await sut.GetImageAsync("https://example.com/logo.png").ConfigureAwait(false));

		_downloadServiceMock.Verify(x => x.DownloadAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task GetImageAsyncShouldNotDownloadALocalLogo()
	{
		_fileProviderMock.Setup(x => x.Exists(It.IsAny<string>())).Returns(false);

		using LogoImageService sut = CreateService();

		Assert.IsNull(await sut.GetImageAsync("logo.png").ConfigureAwait(false));

		_downloadServiceMock.Verify(x => x.DownloadAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	private LogoImageService CreateService()
		=> new(_logoServiceMock.Object, _eventServiceMock.Object, _providerServiceMock.Object,
			_downloadServiceMock.Object, _settings, NullLogger<LogoImageService>.Instance);
}
