// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Security.Cryptography;
using System.Text;

using BB84.IPTV.M3U.Editor.Application.Contracts.Queries;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.Services;

using Moq;

namespace BB84.IPTV.M3U.Editor.Application.Tests.Services;

public sealed partial class LogoServiceTests
{
	private const string RemoteLogoUrl = "https://tv.avm.de/tvapp/logos/hd/das_erste_hd.png";

	[TestMethod]
	public async Task StoreCustomLogoAsyncShouldSaveTheFileUnderTheTvgId()
	{
		_logoStoreServiceMock.Setup(x => x.SaveCustomAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((string folder, string fileName, byte[] content, CancellationToken token) => Path.Combine("custom", folder, fileName));

		string? path = await _sut.StoreCustomLogoAsync(RemoteLogoUrl, "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(Path.Combine("custom", "DasErste.de", $"das_erste_hd-{Hash(RemoteLogoUrl)}.png"), path);
	}

	[TestMethod]
	[DataRow("image/svg+xml")]
	[DataRow("application/octet-stream")]
	public async Task StoreCustomLogoAsyncShouldNameTheFileByWhatWasDownloaded(string contentType)
	{
		const string scriptUrl = "https://logo.example/getlogo.php?id=5";
		_downloadServiceMock.Setup(x => x.DownloadAsync(scriptUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), ContentType = contentType });
		_logoStoreServiceMock.Setup(x => x.SaveCustomAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((string folder, string fileName, byte[] content, CancellationToken token) => fileName);

		string? fileName = await _sut.StoreCustomLogoAsync(scriptUrl, "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual($"getlogo-{Hash(scriptUrl)}.svg", fileName);
	}

	[TestMethod]
	public async Task StoreCustomLogoAsyncShouldNotShareAFileBetweenTwoUrls()
	{
		_logoStoreServiceMock.Setup(x => x.SaveCustomAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((string folder, string fileName, byte[] content, CancellationToken token) => Path.Combine(folder, fileName));

		string? first = await _sut.StoreCustomLogoAsync("https://logo.example/hd/logo.png", "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);
		string? second = await _sut.StoreCustomLogoAsync("https://logo.example/sd/logo.png", "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(first);
		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public async Task StoreCustomLogoAsyncShouldReportAFileThatIsNoImage()
	{
		_downloadServiceMock.Setup(x => x.DownloadAsync(RemoteLogoUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = "<html>Not found</html>"u8.ToArray(), ContentType = "text/html" });

		string? path = await _sut.StoreCustomLogoAsync(RemoteLogoUrl, "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(path);
		_eventServiceMock.Verify(x => x.Publish(It.IsAny<ErrorOccuredEvent>()), Times.Once);
		_logoStoreServiceMock.Verify(x => x.SaveCustomAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task StoreCustomLogoAsyncShouldReportAFileThatIsTooLarge()
	{
		_downloadServiceMock.Setup(x => x.DownloadAsync(RemoteLogoUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new LogoDownloadResponse { Content = new byte[LogoService.MaxCustomLogoBytes + 1], ContentType = "image/png" });

		string? path = await _sut.StoreCustomLogoAsync(RemoteLogoUrl, "DasErste.de", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(path);
		_eventServiceMock.Verify(x => x.Publish(It.IsAny<ErrorOccuredEvent>()), Times.Once);
	}

	[TestMethod]
	public async Task StoreCustomLogoAsyncShouldReportALogoThatCannotBeDownloaded()
	{
		_downloadServiceMock.Setup(x => x.DownloadAsync(RemoteLogoUrl, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((LogoDownloadResponse?)null);

		string? path = await _sut.StoreCustomLogoAsync(RemoteLogoUrl, null, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(path);
		_eventServiceMock.Verify(x => x.Publish(It.IsAny<ErrorOccuredEvent>()), Times.Once);
	}

	[TestMethod]
	public async Task SearchLogosAsyncShouldListTheCustomLogosOfAChannelAndItsFeeds()
	{
		string root = Path.Combine(Path.GetTempPath(), "custom-logos");
		_logoStoreServiceMock.Setup(x => x.GetCustomFiles()).Returns(
		[
			Path.Combine(root, "DasErste.de@HD", "hd.png"),
			Path.Combine(root, "DasErste.de", "sd.png"),
			Path.Combine(root, "ZDF.de", "zdf.png")
		]);

		IPagedList<LogoOptionResponse> logos = await _sut
			.SearchLogosAsync(new LogoSearchQuery { CacheState = LogoCacheFilter.Custom, Channel = "DasErste.de" }, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.HasCount(2, logos);
		Assert.AreEqual("DasErste.de", logos[0].Channel);
		Assert.AreEqual("DasErste.de@HD", logos[1].Channel);
		Assert.IsTrue(logos.All(logo => logo.IsCustom && logo.IsCached && logo.LocalPath == logo.Url));
	}

	private static string Hash(string url)
		=> Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..8];
}
