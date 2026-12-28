// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Presentation.Services;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Models;

using Moq;

namespace BB84.IPTV.M3U.Editor.Application.Tests.ViewModels;

[TestClass]
public sealed class PlaylistViewModelTests
{
	private readonly Mock<IPlaylistService> _playlistServiceMock = new();
	private readonly Mock<IFileService> _fileServiceMock = new();
	private readonly Mock<ILogoService> _logoServiceMock = new();
	private readonly Mock<IFileDialogService> _fileDialogServiceMock = new();
	private readonly Mock<IClipboardService> _clipboardServiceMock = new();
	private readonly Mock<IEventService> _eventServiceMock = new();
	private readonly Mock<INotificationService> _notificationServiceMock = new();
	private readonly PlaylistViewModel _sut;

	public PlaylistViewModelTests()
		=> _sut = new PlaylistViewModel(
			_playlistServiceMock.Object,
			_fileServiceMock.Object,
			_logoServiceMock.Object,
			_fileDialogServiceMock.Object,
			_clipboardServiceMock.Object,
			_eventServiceMock.Object,
			_notificationServiceMock.Object);

	[TestMethod]
	public async Task LoadAsyncShouldOpenThePlaylistWithoutMarkingItDirty()
	{
		await LoadAsync(new EntryModel("First", "http://first"), new EntryModel("Second", "http://second")).ConfigureAwait(false);

		Assert.IsTrue(_sut.HasPlaylist);
		Assert.AreEqual(1, _sut.PlaylistId);
		Assert.AreEqual("My Playlist", _sut.Name);
		Assert.IsFalse(_sut.IsDirty);
		Assert.IsTrue(_sut.IsValid);
		Assert.HasCount(2, _sut.Entries);
		Assert.AreSame(_sut.Entries[0], _sut.SelectedEntry);
	}

	[TestMethod]
	public async Task LoadAsyncShouldClearTheEditorWhenThePlaylistDoesNotExist()
	{
		await LoadAsync(new EntryModel("First", "http://first")).ConfigureAwait(false);
		_playlistServiceMock.Setup(x => x.LoadAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync((IPlaylist?)null);

		bool loaded = await _sut.LoadAsync(2, "Missing", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(loaded);
		Assert.IsFalse(_sut.HasPlaylist);
		Assert.IsEmpty(_sut.Entries);
	}

	[TestMethod]
	public async Task AddEntryShouldMarkDirtyAndRequireAnUrl()
	{
		await LoadAsync().ConfigureAwait(false);

		_sut.AddEntry();

		Assert.IsTrue(_sut.IsDirty);
		Assert.AreSame(_sut.Entries[0], _sut.SelectedEntry);
		Assert.IsFalse(_sut.IsValid);
		Assert.IsFalse(_sut.CanSave);
		Assert.IsNotNull(_sut.ValidationMessage);

		_sut.Entries[0].FilePath = "rtsp://192.168.12.1:554";

		Assert.IsTrue(_sut.IsValid);
		Assert.IsTrue(_sut.CanSave);
	}

	[TestMethod]
	public async Task ChangingEntryOrMetadataShouldMarkDirty()
	{
		await LoadAsync(new EntryModel("First", "http://first")).ConfigureAwait(false);

		_sut.Entries[0].Metadata.TvgId = "DasErste.de";

		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task ChangingHeaderShouldMarkDirty()
	{
		await LoadAsync().ConfigureAwait(false);

		_sut.UrlTvg = "https://epg.example";

		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task EmptyNameShouldBeInvalid()
	{
		await LoadAsync().ConfigureAwait(false);

		_sut.Name = " ";

		Assert.IsFalse(_sut.IsValid);
		Assert.IsFalse(_sut.CanSave);
	}

	[TestMethod]
	public async Task ClearShouldDetachRemovedEntries()
	{
		await LoadAsync(new EntryModel("First", "http://first")).ConfigureAwait(false);
		IEntry removed = _sut.Entries[0];

		_sut.Clear();
		removed.Title = "Changed";
		removed.Metadata.TvgName = "Changed";

		Assert.IsFalse(_sut.IsDirty);
		Assert.IsFalse(_sut.HasPlaylist);
		Assert.IsEmpty(_sut.Entries);
	}

	[TestMethod]
	public async Task MoveSelectedEntriesShouldMoveEntryAndMarkDirty()
	{
		await LoadAsync(new EntryModel("First", "http://first"), new EntryModel("Second", "http://second")).ConfigureAwait(false);
		IEntry first = _sut.Entries[0];

		_sut.MoveSelectedEntries(1);

		Assert.AreSame(first, _sut.Entries[1]);
		Assert.AreSame(first, _sut.SelectedEntry);
		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task MoveSelectedEntriesShouldDoNothingWhileTheViewIsSorted()
	{
		await LoadAsync(new EntryModel("First", "http://first"), new EntryModel("Second", "http://second")).ConfigureAwait(false);
		IEntry first = _sut.Entries[0];
		_sut.IsSorted = true;

		_sut.MoveSelectedEntries(1);

		Assert.IsFalse(_sut.CanReorderEntries);
		Assert.AreSame(first, _sut.Entries[0]);

		_sut.IsSorted = false;
		_sut.MoveSelectedEntries(1);

		Assert.IsTrue(_sut.CanReorderEntries);
		Assert.AreSame(first, _sut.Entries[1]);
	}

	[TestMethod]
	public async Task SaveAsyncShouldStoreNameAndEntriesAndClearDirty()
	{
		await LoadAsync(new EntryModel("First", "http://first")).ConfigureAwait(false);
		_sut.Name = "Renamed";
		IPlaylist? saved = null;
		_playlistServiceMock.Setup(x => x.UpdateAsync(1, "Renamed", It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()))
			.Callback<int, string, IPlaylist, CancellationToken>((id, name, playlist, token) => saved = playlist)
			.ReturnsAsync(true);

		bool result = await _sut.SaveAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(result);
		Assert.IsFalse(_sut.IsDirty);
		Assert.AreEqual("http://first", saved!.Entries.Single().FilePath);
	}

	[TestMethod]
	public async Task SaveAsyncShouldNotStoreAnInvalidPlaylist()
	{
		await LoadAsync().ConfigureAwait(false);
		_sut.AddEntry();

		bool result = await _sut.SaveAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result);
		Assert.IsTrue(_sut.IsDirty);
		_playlistServiceMock.Verify(x => x.UpdateAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IPlaylist>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[TestMethod]
	public async Task MergeFileAsyncShouldAppendEntriesAndMarkDirty()
	{
		await LoadAsync(new EntryModel("First", "http://first")).ConfigureAwait(false);
		Mock<IPlaylist> merged = new();
		merged.SetupGet(x => x.Entries).Returns([new EntryModel("Second", "http://second"), new EntryModel("Third", "http://third")]);
		_fileServiceMock.Setup(x => x.LoadAsync("other.m3u", It.IsAny<CancellationToken>())).ReturnsAsync(merged.Object);

		int appended = await _sut.MergeFileAsync("other.m3u", TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, appended);
		Assert.HasCount(3, _sut.Entries);
		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task TheSelectedEntryShouldShowTheCachedFileItsLogoStandsFor()
	{
		_logoServiceMock.Setup(x => x.GetPathsByUrlAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Dictionary<string, string> { ["https://logo.example/ard.png"] = "/logos/ard.png" });

		await LoadAsync(
			new EntryModel("Cached", "http://first", metadata: new MetadataModel { TvgLogo = "https://logo.example/ard.png" }),
			new EntryModel("Not cached", "http://second", metadata: new MetadataModel { TvgLogo = "https://logo.example/zdf.png" }),
			new EntryModel("Own file", "http://third", metadata: new MetadataModel { TvgLogo = "/home/user/camera.png" }),
			new EntryModel("No logo", "http://fourth")).ConfigureAwait(false);

		Assert.AreEqual("/logos/ard.png", _sut.SelectedEntryLogoPath, "The URL of a cached logo shows its file.");

		_sut.SelectedEntry = _sut.Entries[1];
		Assert.IsNull(_sut.SelectedEntryLogoPath, "A logo that is not cached has no file.");

		_sut.SelectedEntry = _sut.Entries[2];
		Assert.AreEqual("/home/user/camera.png", _sut.SelectedEntryLogoPath, "A logo that is a path is the file.");

		_sut.SelectedEntry = _sut.Entries[3];
		Assert.IsNull(_sut.SelectedEntryLogoPath);
	}

	[TestMethod]
	public async Task BrowseLogoAsyncShouldAssignThePickedFileAndMarkDirty()
	{
		_fileDialogServiceMock.Setup(x => x.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>()))
			.ReturnsAsync("/home/user/camera.png");
		await LoadAsync(new EntryModel("Local camera", "rtsp://192.168.12.1:554")).ConfigureAwait(false);

		await _sut.BrowseLogoAsync().ConfigureAwait(false);

		Assert.AreEqual("/home/user/camera.png", _sut.SelectedEntry?.Metadata.TvgLogo);
		Assert.AreEqual("/home/user/camera.png", _sut.SelectedEntryLogoPath);
		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task BrowseLogoAsyncShouldChangeNothingWhenTheDialogIsCancelled()
	{
		_fileDialogServiceMock.Setup(x => x.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>()))
			.ReturnsAsync((string?)null);
		await LoadAsync(new EntryModel("Local camera", "rtsp://192.168.12.1:554")).ConfigureAwait(false);

		await _sut.BrowseLogoAsync().ConfigureAwait(false);

		Assert.IsNull(_sut.SelectedEntry?.Metadata.TvgLogo);
		Assert.IsFalse(_sut.IsDirty);
	}

	[TestMethod]
	public async Task BrowseLogoAsyncShouldReportWhatTheDialogThrew()
	{
		_fileDialogServiceMock.Setup(x => x.ShowOpenFileDialogAsync(It.IsAny<string>(), It.IsAny<string>()))
			.ThrowsAsync(new InvalidOperationException("No window is available."));
		await LoadAsync(new EntryModel("Local camera", "rtsp://192.168.12.1:554")).ConfigureAwait(false);

		await _sut.BrowseLogoAsync().ConfigureAwait(false);

		_eventServiceMock.Verify(x => x.Publish(It.IsAny<ErrorOccuredEvent>()), Times.Once);
	}

	[TestMethod]
	public async Task CopyLogoPathAsyncShouldCopyTheFileAndFallBackToTheValue()
	{
		_logoServiceMock.Setup(x => x.GetPathsByUrlAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Dictionary<string, string> { ["https://logo.example/ard.png"] = "/logos/ard.png" });

		await LoadAsync(
			new EntryModel("Cached", "http://first", metadata: new MetadataModel { TvgLogo = "https://logo.example/ard.png" }),
			new EntryModel("Not cached", "http://second", metadata: new MetadataModel { TvgLogo = "https://logo.example/zdf.png" })).ConfigureAwait(false);

		await _sut.CopyLogoPathAsync().ConfigureAwait(false);

		_sut.SelectedEntry = _sut.Entries[1];
		await _sut.CopyLogoPathAsync().ConfigureAwait(false);

		_clipboardServiceMock.Verify(x => x.SetTextAsync("/logos/ard.png"), Times.Once);
		_clipboardServiceMock.Verify(x => x.SetTextAsync("https://logo.example/zdf.png"), Times.Once,
			"A logo that is not cached is copied as it is.");
	}

	[TestMethod]
	public async Task SelectEntriesShouldShowSharedValuesAndPlaceholdersForDifferentOnes()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { TvgId = "a", GroupTitle = "News" }),
			new EntryModel("B", "http://b", metadata: new MetadataModel { TvgId = "b", GroupTitle = "News" })).ConfigureAwait(false);

		SelectAll();

		Assert.IsTrue(_sut.IsMultiSelection);
		Assert.IsFalse(_sut.SelectedEntryVisible);
		Assert.AreEqual("News", _sut.BulkGroupTitle.Value);
		Assert.IsNull(_sut.BulkGroupTitle.Placeholder);
		Assert.IsNull(_sut.BulkTvgId.Value);
		Assert.IsNotNull(_sut.BulkTvgId.Placeholder);
	}

	[TestMethod]
	public async Task ApplyBulkEditShouldWriteOnlyTouchedFieldsAndKeepOtherAttributes()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { TvgId = "a", TvgName = "A", GroupTitle = "News" }),
			new EntryModel("B", "http://b", metadata: new MetadataModel { TvgId = "b", TvgName = "B", GroupTitle = "Misc" }),
			new EntryModel("C", "http://c", metadata: new MetadataModel { TvgId = "c", GroupTitle = "News", AdditionalAttributes = "catchup=\"append\" tvg-country=\"DE\"" })).ConfigureAwait(false);
		SelectAll();

		_sut.BulkGroupTitle.Value = "Nachrichten";
		_sut.BulkTvgName.Value = string.Empty;
		_sut.BulkAttributeName = "catchup";
		_sut.BulkAttributeValue = "default";
		_sut.ApplyBulkEdit();

		Assert.IsTrue(_sut.Entries.All(entry => entry.Metadata.GroupTitle == "Nachrichten"));
		Assert.IsTrue(_sut.Entries.All(entry => entry.Metadata.TvgName is null), "A touched, emptied field clears the value.");
		CollectionAssert.AreEqual((string[])["a", "b", "c"], _sut.Entries.Select(entry => entry.Metadata.TvgId).ToArray());
		Assert.AreEqual("catchup=\"default\"", _sut.Entries[0].Metadata.AdditionalAttributes);
		Assert.AreEqual("catchup=\"default\" tvg-country=\"DE\"", _sut.Entries[2].Metadata.AdditionalAttributes);
		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task ApplyBulkEditWithEmptyAttributeValueShouldRemoveTheAttribute()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { AdditionalAttributes = "catchup=\"append\"" }),
			new EntryModel("B", "http://b", metadata: new MetadataModel { AdditionalAttributes = "tvg-country=\"DE\" catchup=\"append\"" })).ConfigureAwait(false);
		SelectAll();

		_sut.BulkAttributeName = "catchup";
		_sut.ApplyBulkEdit();

		Assert.IsNull(_sut.Entries[0].Metadata.AdditionalAttributes);
		Assert.AreEqual("tvg-country=\"DE\"", _sut.Entries[1].Metadata.AdditionalAttributes);
	}

	[TestMethod]
	public async Task ApplyBulkEditWithAnInvalidAttributeNameShouldReportItAndWriteNothing()
	{
		await LoadAsync(new EntryModel("A", "http://a"), new EntryModel("B", "http://b")).ConfigureAwait(false);
		SelectAll();

		_sut.BulkTvgId.Value = "same.de";
		_sut.BulkAttributeName = "group-title";
		_sut.ApplyBulkEdit();

		_eventServiceMock.Verify(x => x.Publish(It.IsAny<ErrorOccuredEvent>()), Times.Once);
		Assert.IsNull(_sut.Entries[0].Metadata.TvgId);
		Assert.IsNull(_sut.Entries[1].Metadata.TvgId);
	}

	[TestMethod]
	public async Task SelectEntriesShouldShowSharedFlagsAndNullForDifferentOnes()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { Censored = true, Radio = true }),
			new EntryModel("B", "http://b", metadata: new MetadataModel { Censored = false, Radio = true })).ConfigureAwait(false);

		SelectAll();

		Assert.IsNull(_sut.BulkCensored.Value);
		Assert.IsTrue(_sut.BulkRadio.Value);
		Assert.IsFalse(_sut.BulkRadio.IsTouched);
	}

	[TestMethod]
	public async Task ApplyBulkEditShouldWriteOnlyTouchedFlags()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { Censored = true }),
			new EntryModel("B", "http://b")).ConfigureAwait(false);
		SelectAll();

		_sut.BulkRadio.Value = true;
		_sut.ApplyBulkEdit();

		Assert.IsTrue(_sut.Entries.All(entry => entry.Metadata.Radio));
		CollectionAssert.AreEqual((bool[])[true, false], _sut.Entries.Select(entry => entry.Metadata.Censored).ToArray(), "An untouched flag keeps the value of each entry.");
		Assert.IsTrue(_sut.IsDirty);
	}

	[TestMethod]
	public async Task ApplyBulkEditWithAFlagSetBackToUndeterminedShouldKeepTheValues()
	{
		await LoadAsync(
			new EntryModel("A", "http://a", metadata: new MetadataModel { Censored = true }),
			new EntryModel("B", "http://b")).ConfigureAwait(false);
		SelectAll();

		_sut.BulkCensored.Value = false;
		_sut.BulkCensored.Value = null;
		_sut.ApplyBulkEdit();

		CollectionAssert.AreEqual((bool[])[true, false], _sut.Entries.Select(entry => entry.Metadata.Censored).ToArray());
	}

	[TestMethod]
	public async Task ApplyBulkEditWithAnEmptiedTitleShouldKeepTheTitles()
	{
		await LoadAsync(new EntryModel("A", "http://a"), new EntryModel("B", "http://b")).ConfigureAwait(false);
		SelectAll();

		_sut.BulkTitle.Value = "x";
		_sut.BulkTitle.Value = string.Empty;
		_sut.ApplyBulkEdit();

		Assert.AreEqual("A", _sut.Entries[0].Title);
		Assert.AreEqual("B", _sut.Entries[1].Title);
	}

	[TestMethod]
	public async Task MoveSelectedEntriesShouldMoveTheSelectionAsOneBlock()
	{
		await LoadAsync(
			new EntryModel("A", "http://a"), new EntryModel("B", "http://b"), new EntryModel("C", "http://c"),
			new EntryModel("D", "http://d"), new EntryModel("E", "http://e")).ConfigureAwait(false);
		Select(1, 3);

		_sut.MoveSelectedEntries(-1);

		CollectionAssert.AreEqual((string[])["B", "D", "A", "C", "E"], _sut.Entries.Select(entry => entry.Title).ToArray());
		CollectionAssert.AreEqual((string[])["B", "D"], _sut.SelectedEntries.Select(entry => entry.Title).ToArray());

		_sut.MoveTargetPosition = 99;
		_sut.MoveSelectedEntriesToTarget();

		CollectionAssert.AreEqual((string[])["A", "C", "E", "B", "D"], _sut.Entries.Select(entry => entry.Title).ToArray());
	}

	[TestMethod]
	public async Task RemoveSelectedEntriesAsyncShouldRemoveAllAfterOneConfirmation()
	{
		await LoadAsync(new EntryModel("A", "http://a"), new EntryModel("B", "http://b"), new EntryModel("C", "http://c")).ConfigureAwait(false);
		_notificationServiceMock.SetupSequence(x => x.ShowQuestionAsync(It.IsAny<string>()))
			.ReturnsAsync(NotificationResult.No)
			.ReturnsAsync(NotificationResult.Yes);
		Select(0, 1);

		await _sut.RemoveSelectedEntriesAsync().ConfigureAwait(false);
		Assert.HasCount(3, _sut.Entries, "Declined, nothing is removed.");

		await _sut.RemoveSelectedEntriesAsync().ConfigureAwait(false);

		Assert.HasCount(1, _sut.Entries);
		Assert.AreEqual("C", _sut.SelectedEntry?.Title);
		_notificationServiceMock.Verify(x => x.ShowQuestionAsync(It.IsAny<string>()), Times.Exactly(2));
	}

	private void SelectAll()
		=> Select([.. Enumerable.Range(0, _sut.Entries.Count)]);

	private void Select(params int[] indexes)
	{
		_sut.SelectedEntry = _sut.Entries[indexes[0]];
		_sut.SelectEntries(indexes.Select(index => _sut.Entries[index]));
	}

	private async Task LoadAsync(params EntryModel[] entries)
	{
		_playlistServiceMock.Setup(x => x.LoadAsync(1, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new PlaylistModel(new PlaylistModel(), entries));

		await _sut.LoadAsync(1, "My Playlist").ConfigureAwait(false);
	}

	public TestContext TestContext { get; set; }
}