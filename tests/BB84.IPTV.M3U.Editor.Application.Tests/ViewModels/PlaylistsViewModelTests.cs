// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Presentation.Services;
using BB84.IPTV.M3U.Editor.Application.Contracts.Queries;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Models;

using Moq;

namespace BB84.IPTV.M3U.Editor.Application.Tests.ViewModels;

[TestClass]
public sealed class PlaylistsViewModelTests
{
	private readonly Mock<IPlaylistService> _playlistServiceMock = new();
	private readonly Mock<IFileDialogService> _fileDialogServiceMock = new();
	private readonly Mock<INotificationService> _notificationServiceMock = new();
	private readonly Mock<IEventService> _eventServiceMock = new();
	private readonly PlaylistsViewModel _sut;
	private Action<PlaylistSavedEvent> _playlistSaved = default!;

	/// <summary>
	/// The stored playlists the service mock reads, writes and pages over.
	/// </summary>
	private readonly List<PlaylistSummaryResponse> _storedPlaylists = [];

	public PlaylistsViewModelTests()
	{
		_eventServiceMock.Setup(x => x.Subscribe(It.IsAny<Action<PlaylistSavedEvent>>()))
			.Callback((Action<PlaylistSavedEvent> handler) => _playlistSaved = handler);

		PlaylistViewModel editor = new(_playlistServiceMock.Object, new Mock<IFileService>().Object, new Mock<ILogoService>().Object, new Mock<IFileDialogService>().Object, new Mock<IClipboardService>().Object, _eventServiceMock.Object, _notificationServiceMock.Object);
		_sut = new PlaylistsViewModel(_playlistServiceMock.Object, _fileDialogServiceMock.Object, _notificationServiceMock.Object, new Mock<INavigationService>().Object, _eventServiceMock.Object, editor);

		SetupPlaylists(
			new PlaylistSummaryResponse { Id = 1, Name = "First", EntryCount = 1 },
			new PlaylistSummaryResponse { Id = 2, Name = "Second", EntryCount = 0 });
		_playlistServiceMock.Setup(x => x.LoadAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => new PlaylistModel(new PlaylistModel(), [new EntryModel("Entry", "http://entry")]));
		_playlistServiceMock.Setup(x => x.UpdateAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
	}

	[TestMethod]
	public async Task LoadPlaylistsAsyncShouldKeepTheOpenPlaylist()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await _sut.OpenAsync(_sut.Playlists[1]).ConfigureAwait(false);

		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, _sut.Playlists);
		Assert.AreEqual(2, _sut.CurrentPlaylist!.Id);
		Assert.AreSame(_sut.Playlists[1], _sut.CurrentPlaylist);
	}

	[TestMethod]
	public async Task OpenAsyncShouldLoadThePlaylistIntoTheEditor()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);

		bool opened = await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);

		Assert.IsTrue(opened);
		Assert.AreSame(_sut.Playlists[0], _sut.CurrentPlaylist);
		Assert.AreEqual("First", _sut.Editor.Name);
		Assert.IsFalse(_sut.SaveCommand.CanExecute());
		Assert.IsTrue(_sut.DeleteCommand.CanExecute());
	}

	[TestMethod]
	public async Task OpenAsyncShouldSaveChangesWhenTheUserAnswersYes()
	{
		await OpenFirstWithChangesAsync(NotificationResult.Yes).ConfigureAwait(false);

		bool opened = await _sut.OpenAsync(_sut.Playlists[1]).ConfigureAwait(false);

		Assert.IsTrue(opened);
		Assert.AreEqual("Second", _sut.Editor.Name);
		Assert.AreEqual("First changed", _sut.Playlists[0].Name);
		_playlistServiceMock.Verify(x => x.UpdateAsync(1, "First changed", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Once);
	}

	[TestMethod]
	public async Task OpenAsyncShouldDiscardChangesWhenTheUserAnswersNo()
	{
		await OpenFirstWithChangesAsync(NotificationResult.No).ConfigureAwait(false);

		bool opened = await _sut.OpenAsync(_sut.Playlists[1]).ConfigureAwait(false);

		Assert.IsTrue(opened);
		Assert.AreEqual("Second", _sut.Editor.Name);
		Assert.AreEqual("First", _sut.Playlists[0].Name);
		_playlistServiceMock.Verify(x => x.UpdateAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task OpenAsyncShouldStayWhenTheUserClosesTheQuestion()
	{
		await OpenFirstWithChangesAsync(NotificationResult.None).ConfigureAwait(false);

		bool opened = await _sut.OpenAsync(_sut.Playlists[1]).ConfigureAwait(false);

		Assert.IsFalse(opened);
		Assert.AreSame(_sut.Playlists[0], _sut.CurrentPlaylist);
		Assert.AreEqual("First changed", _sut.Editor.Name);
		Assert.IsTrue(_sut.Editor.IsDirty);
	}

	[TestMethod]
	public async Task ConfirmCloseAsyncShouldNotSaveAnInvalidPlaylist()
	{
		await OpenFirstWithChangesAsync(NotificationResult.Yes).ConfigureAwait(false);
		_sut.Editor.Name = string.Empty;

		bool canClose = await _sut.ConfirmCloseAsync().ConfigureAwait(false);

		Assert.IsFalse(canClose);
		_notificationServiceMock.Verify(x => x.ShowWarningAsync(It.IsAny<string>()), Times.Once);
		_playlistServiceMock.Verify(x => x.UpdateAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task NewCommandShouldCreateAndOpenAPlaylistWithAUniqueName()
	{
		SetupPlaylists(new PlaylistSummaryResponse { Id = 1, Name = "New Playlist", EntryCount = 0 });
		_playlistServiceMock.Setup(x => x.CreateAsync(It.IsAny<string>(), It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>())).ReturnsAsync(7);
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);

		await _sut.NewCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.CreateAsync("New Playlist (2)", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Once);
		Assert.AreEqual(7, _sut.CurrentPlaylist!.Id);
		Assert.AreEqual(7, _sut.Editor.PlaylistId);
	}

	[TestMethod]
	[DataRow(NotificationResult.Yes, true)]
	[DataRow(NotificationResult.No, false)]
	public async Task DeleteCommandShouldDeleteOnlyWhenConfirmed(NotificationResult answer, bool deleted)
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);
		_notificationServiceMock.Setup(x => x.ShowQuestionAsync(It.IsAny<string>())).ReturnsAsync(answer);

		await _sut.DeleteCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.DeleteAsync(1, It.IsAny<CancellationToken>()), deleted ? Times.Once() : Times.Never());
		Assert.HasCount(deleted ? 1 : 2, _sut.Playlists);
		Assert.AreEqual(!deleted, _sut.Editor.HasPlaylist);
	}

	[TestMethod]
	public async Task ImportCommandShouldImportAndOpenThePlaylist()
	{
		_fileDialogServiceMock.Setup(x => x.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("tv.m3u");
		_playlistServiceMock.Setup(x => x.ImportAsync("tv.m3u", null, It.IsAny<CancellationToken>())).ReturnsAsync(2);

		await _sut.ImportCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, _sut.CurrentPlaylist!.Id);
		Assert.AreEqual("Second", _sut.Editor.Name);
		_eventServiceMock.Verify(x => x.Publish(It.IsAny<DelayedStatusChangedEvent>()), Times.Once);
	}

	[TestMethod]
	public async Task ImportCommandShouldStoreTheRemoteLogosWhenTheUserAgrees()
	{
		_fileDialogServiceMock.Setup(x => x.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("tv.m3u");
		_playlistServiceMock.Setup(x => x.ImportAsync("tv.m3u", null, It.IsAny<CancellationToken>())).ReturnsAsync(2);
		_playlistServiceMock.Setup(x => x.CountRemoteLogosToOfferAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync(5);
		_playlistServiceMock.Setup(x => x.StoreRemoteLogosAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync((4, 5));
		_notificationServiceMock.Setup(x => x.ShowQuestionAsync(It.IsAny<string>())).ReturnsAsync(NotificationResult.Yes);

		await _sut.ImportCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.StoreRemoteLogosAsync(2, It.IsAny<CancellationToken>()), Times.Once);
		_playlistServiceMock.Verify(x => x.LoadAsync(2, It.IsAny<CancellationToken>()), Times.Exactly(2), "The editor shows the stored files.");
		_eventServiceMock.Verify(x => x.Publish(It.Is<PlaylistSavedEvent>(e => e.PlaylistId == 2)), Times.Once);
	}

	[TestMethod]
	public async Task OpenAsyncShouldRememberWhenTheUserDeclinesToStoreRemoteLogos()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);
		_playlistServiceMock.Setup(x => x.CountRemoteLogosToOfferAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(2);
		_notificationServiceMock.Setup(x => x.ShowQuestionAsync(It.IsAny<string>())).ReturnsAsync(NotificationResult.No);

		_ = await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.DeclineRemoteLogosAsync(1, It.IsAny<CancellationToken>()), Times.Once);
		_playlistServiceMock.Verify(x => x.StoreRemoteLogosAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task OpenAsyncShouldNotAskWithoutRemoteLogosToOffer()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_ = await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);

		_notificationServiceMock.Verify(x => x.ShowQuestionAsync(It.IsAny<string>()), Times.Never);
	}

	[TestMethod]
	public async Task StoreRemoteLogosCommandShouldSavePendingChangesFirst()
	{
		await OpenFirstWithChangesAsync(NotificationResult.None).ConfigureAwait(false);

		await _sut.StoreRemoteLogosCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.UpdateAsync(1, "First changed", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Once);
		_playlistServiceMock.Verify(x => x.StoreRemoteLogosAsync(1, It.IsAny<CancellationToken>()), Times.Once);
	}

	[TestMethod]
	public async Task ExportCommandShouldSavePendingChangesFirst()
	{
		await OpenFirstWithChangesAsync(NotificationResult.None).ConfigureAwait(false);
		_fileDialogServiceMock.Setup(x => x.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>(), "First changed.m3u")).ReturnsAsync("out.m3u");
		_playlistServiceMock.Setup(x => x.ExportAsync(1, "out.m3u", It.IsAny<CancellationToken>())).ReturnsAsync(true);

		await _sut.ExportCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_playlistServiceMock.Verify(x => x.UpdateAsync(1, "First changed", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Once);
		_playlistServiceMock.Verify(x => x.ExportAsync(1, "out.m3u", It.IsAny<CancellationToken>()), Times.Once);
		Assert.IsFalse(_sut.Editor.IsDirty);
	}

	[TestMethod]
	public async Task SaveCommandShouldBeEnabledOnlyForValidChanges()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);
		int changed = 0;
		_sut.SaveCommand.CanExecuteChanged += (s, e) => changed++;

		_sut.Editor.Name = "Renamed";

		Assert.IsTrue(_sut.SaveCommand.CanExecute());
		Assert.IsGreaterThan(0, changed);

		_sut.Editor.AddEntry();

		Assert.IsFalse(_sut.SaveCommand.CanExecute());
	}

	[TestMethod]
	public async Task APlaylistSavedElsewhereShouldBeReloadedWhenThereAreNoChanges()
	{
		await _sut.LoadPlaylistsAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);
		SetupStoredLogo();

		_playlistSaved(new PlaylistSavedEvent(new object(), 1, "First", 1));

		Assert.AreEqual("http://logo", _sut.Editor.Entries[0].Metadata.TvgLogo);

		_sut.Editor.Name = "First changed";
		await _sut.SaveCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		// The reloaded version is the stored one, so there is nothing to ask.
		_notificationServiceMock.Verify(x => x.ShowQuestionAsync(It.IsAny<string>()), Times.Never);
		_playlistServiceMock.Verify(x => x.UpdateAsync(1, "First changed", It.Is<IPlaylist>(playlist => playlist.Entries.Single().Metadata.TvgLogo == "http://logo"), It.IsAny<CancellationToken>()), Times.Once);
		_eventServiceMock.Verify(x => x.Publish(It.Is<PlaylistSavedEvent>(e => e.Source == _sut && e.PlaylistId == 1 && e.Name == "First changed")), Times.Once);
	}

	[TestMethod]
	[DataRow(NotificationResult.Yes, true)]
	[DataRow(NotificationResult.No, false)]
	[DataRow(NotificationResult.None, false)]
	public async Task SavingOverAPlaylistSavedElsewhereShouldAskFirst(NotificationResult answer, bool saved)
	{
		await OpenFirstWithChangesAsync(answer).ConfigureAwait(false);

		_playlistSaved(new PlaylistSavedEvent(new object(), 1, "First", 1));

		Assert.AreEqual("First changed", _sut.Editor.Name);

		await _sut.SaveCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		_notificationServiceMock.Verify(x => x.ShowQuestionAsync(It.IsAny<string>()), Times.Once);
		_playlistServiceMock.Verify(x => x.UpdateAsync(1, "First changed", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), saved ? Times.Once() : Times.Never());
		Assert.AreEqual(!saved, _sut.Editor.IsDirty);
	}

	[TestMethod]
	public async Task AnotherPlaylistOrAnOwnSaveShouldNotAskBeforeSaving()
	{
		await OpenFirstWithChangesAsync(NotificationResult.No).ConfigureAwait(false);

		_playlistSaved(new PlaylistSavedEvent(new object(), 2, "Second", 3));
		_playlistSaved(new PlaylistSavedEvent(_sut, 1, "First", 1));
		await _sut.SaveCommand.ExecuteAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(3, _sut.Playlists[1].EntryCount);
		Assert.IsFalse(_sut.Editor.IsDirty);
		_notificationServiceMock.Verify(x => x.ShowQuestionAsync(It.IsAny<string>()), Times.Never);
	}

	/// <summary>
	/// Lets the stored playlist carry a logo, as if the logo screen had saved it.
	/// </summary>
	private void SetupStoredLogo()
		=> _playlistServiceMock.Setup(x => x.LoadAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => new PlaylistModel(new PlaylistModel(), [new EntryModel("Entry", "http://entry", metadata: new MetadataModel { TvgLogo = "http://logo" })]));

	private async Task OpenFirstWithChangesAsync(NotificationResult answer)
	{
		await _sut.LoadPlaylistsAsync().ConfigureAwait(false);
		await _sut.OpenAsync(_sut.Playlists[0]).ConfigureAwait(false);
		_sut.Editor.Name = "First changed";
		_notificationServiceMock.Setup(x => x.ShowQuestionAsync(It.IsAny<string>())).ReturnsAsync(answer);
	}

	/// <summary>
	/// Lets the service return the <paramref name="summaries"/> as the requested page.
	/// </summary>
	private void SetupPlaylists(params PlaylistSummaryResponse[] summaries)
	{
		_storedPlaylists.Clear();
		_storedPlaylists.AddRange(summaries);

		_playlistServiceMock.Setup(x => x.GetPlaylistsAsync(It.IsAny<PlaylistSearchQuery?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((PlaylistSearchQuery? query, CancellationToken _)
				=> _storedPlaylists.ToPagedList(query?.PageNumber ?? 1, query?.PageSize ?? PlaylistsViewModel.PageSize));

		_playlistServiceMock.Setup(x => x.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((int id, CancellationToken _) => _storedPlaylists.RemoveAll(playlist => playlist.Id == id) > 0);
	}

	public TestContext TestContext { get; set; }
}