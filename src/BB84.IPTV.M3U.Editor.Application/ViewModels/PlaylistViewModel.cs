// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

using BB84.Eventing;
using BB84.Extensions;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Presentation.Services;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Extensions;
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.Services;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Enumerators;
using BB84.IPTV.M3U.Editor.Domain.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the editor of one stored playlist: its name, header and entries.
/// </summary>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class PlaylistViewModel : ViewModelBase
{
	private readonly IPlaylistService _playlistService;
	private readonly IFileService _fileService;
	private readonly ILogoService _logoService;
	private readonly IFileDialogService _fileDialogService;
	private readonly IClipboardService _clipboardService;
	private readonly IEventService _eventService;
	private readonly INotificationService _notificationService;
	private List<IEntry> _selectedEntries = [];
	private IReadOnlyDictionary<string, string> _pathsByUrl = new Dictionary<string, string>();
	private string? _additionalAttributes;
	private bool _suppressDirtyTracking;

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaylistViewModel"/> class.
	/// </summary>
	/// <param name="playlistService">The service that loads and saves stored playlists.</param>
	/// <param name="fileService">The file service used to read playlists to merge.</param>
	/// <param name="logoService">The service that knows which logos are cached.</param>
	/// <param name="fileDialogService">The service that shows file dialogs.</param>
	/// <param name="clipboardService">The service that copies a path to the clipboard.</param>
	/// <param name="eventService">The service that publishes error events.</param>
	/// <param name="notificationService">The service that asks before several entries are removed.</param>
	public PlaylistViewModel(
		IPlaylistService playlistService,
		IFileService fileService,
		ILogoService logoService,
		IFileDialogService fileDialogService,
		IClipboardService clipboardService,
		IEventService eventService,
		INotificationService notificationService)
	{
		_playlistService = playlistService;
		_fileService = fileService;
		_logoService = logoService;
		_fileDialogService = fileDialogService;
		_clipboardService = clipboardService;
		_eventService = eventService;
		_notificationService = notificationService;
		_name = string.Empty;
		_urlTvg = string.Empty;
		_bulkAttributeName = string.Empty;
		_bulkAttributeValue = string.Empty;
		_moveTargetPosition = 1;
		BulkTitle = new(entry => entry.Title, (entry, value) =>
		{
			// An empty title is never wanted, so clearing the field keeps the title of each entry.
			if (value is not null)
				entry.Title = value;
		});
		BulkTvgId = new(entry => entry.Metadata.TvgId, (entry, value) => entry.Metadata.TvgId = value);
		BulkTvgName = new(entry => entry.Metadata.TvgName, (entry, value) => entry.Metadata.TvgName = value);
		BulkTvgLogo = new(entry => entry.Metadata.TvgLogo, (entry, value) => entry.Metadata.TvgLogo = value);
		BulkGroupId = new(entry => entry.Metadata.GroupId, (entry, value) => entry.Metadata.GroupId = value);
		BulkGroupTitle = new(entry => entry.Metadata.GroupTitle, (entry, value) => entry.Metadata.GroupTitle = value);
		BulkCensored = new(entry => entry.Metadata.Censored, (entry, value) => entry.Metadata.Censored = value);
		BulkRadio = new(entry => entry.Metadata.Radio, (entry, value) => entry.Metadata.Radio = value);
		Entries = [];
		Entries.CollectionChanged += (s, e) => OnEntriesCollectionChanged(e);
	}

	/// <summary>
	/// Gets the identifier of the stored playlist being edited, <see langword="null"/> if none is open.
	/// </summary>
	[AlsoNotify(nameof(HasPlaylist))]
	public partial int? PlaylistId { get; private set; }

	/// <summary>
	/// Indicates whether a stored playlist is open in the editor.
	/// </summary>
	public bool HasPlaylist
		=> PlaylistId.HasValue;

	/// <summary>
	/// Gets or sets the name of the playlist.
	/// </summary>
	public partial string Name { get; set; }

	/// <summary>
	/// Gets or sets the URL for the TV guide.
	/// </summary>
	public partial string UrlTvg { get; set; }

	/// <summary>
	/// Gets or sets the cache period in milliseconds.
	/// </summary>
	public partial int Cache { get; set; }

	/// <summary>
	/// Gets or sets the deinterlace method.
	/// </summary>
	public partial Deinterlace Deinterlace { get; set; }

	/// <summary>
	/// Gets or sets the refresh period in seconds.
	/// </summary>
	public partial int Refresh { get; set; }

	/// <summary>
	/// Indicates whether the selected entry is visible, which it is not while several entries are selected.
	/// </summary>
	public bool SelectedEntryVisible
		=> SelectedEntry is not null && !IsMultiSelection;

	/// <summary>
	/// Gets the entries selected in the view, in playlist order.
	/// </summary>
	public IReadOnlyList<IEntry> SelectedEntries
		=> _selectedEntries;

	/// <summary>
	/// Indicates whether several entries are selected, which are then edited together.
	/// </summary>
	public bool IsMultiSelection
		=> _selectedEntries.Count > 1;

	/// <summary>
	/// Gets the title of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkTitle { get; }

	/// <summary>
	/// Gets the <c>tvg-id</c> of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkTvgId { get; }

	/// <summary>
	/// Gets the <c>tvg-name</c> of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkTvgName { get; }

	/// <summary>
	/// Gets the <c>tvg-logo</c> of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkTvgLogo { get; }

	/// <summary>
	/// Gets the <c>group_id</c> of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkGroupId { get; }

	/// <summary>
	/// Gets the <c>group-title</c> of the selected entries.
	/// </summary>
	public BulkEditFieldViewModel BulkGroupTitle { get; }

	/// <summary>
	/// Gets the <c>censored</c> flag of the selected entries.
	/// </summary>
	public BulkEditFlagViewModel BulkCensored { get; }

	/// <summary>
	/// Gets the <c>radio</c> flag of the selected entries.
	/// </summary>
	public BulkEditFlagViewModel BulkRadio { get; }

	/// <summary>
	/// Gets or sets the key of an additional attribute set on every selected entry, e.g. <c>catchup</c>.
	/// </summary>
	public partial string BulkAttributeName { get; set; }

	/// <summary>
	/// Gets or sets the value of the additional attribute, an empty value removes it.
	/// </summary>
	public partial string BulkAttributeValue { get; set; }

	/// <summary>
	/// Gets or sets the position, counted from 1, the selected entries are moved to.
	/// </summary>
	public partial int MoveTargetPosition { get; set; }

	/// <summary>
	/// Gets or sets the currently selected playlist entry.
	/// </summary>
	[AlsoNotify(nameof(SelectedEntryVisible), nameof(SelectedEntryLogoPath), nameof(SelectedEntryLogo))]
	public partial IEntry? SelectedEntry { get; set; }

	/// <summary>
	/// Gets the cached file the logo of the selected entry stands for, <see langword="null"/> if the
	/// entry has no logo or the logo is neither cached nor a path.
	/// </summary>
	/// <remarks>
	/// The <c>tvg-logo</c> of an entry is usually the URL the catalog knows, and the file it was
	/// downloaded to is what a player on this machine reads without the network.
	/// </remarks>
	public string? SelectedEntryLogoPath
		=> ResolveCachedPath(SelectedEntry?.Metadata.TvgLogo);

	/// <summary>
	/// Gets the logo the selected entry shows: the cached file if there is one, the <c>tvg-logo</c>
	/// itself otherwise, which the view may load from the network.
	/// </summary>
	public string? SelectedEntryLogo
		=> SelectedEntryLogoPath ?? SelectedEntry?.Metadata.TvgLogo;

	/// <summary>
	/// Gets the collection of playlist entries.
	/// </summary>
	public ObservableCollection<IEntry> Entries { get; }

	/// <summary>
	/// Gets or sets a value indicating whether the view shows the entries in a sort order of its own.
	/// </summary>
	/// <remarks>
	/// Sorting a view does not change the order of <see cref="Entries"/>, which is the order the
	/// playlist is written in, so the entries are not reordered while a sort is applied.
	/// </remarks>
	[AlsoNotify(nameof(CanReorderEntries))]
	public partial bool IsSorted { get; set; }

	/// <summary>
	/// Indicates whether the entries can be reordered, which needs the row order to be the playlist order.
	/// </summary>
	public bool CanReorderEntries
		=> !IsSorted;

	/// <summary>
	/// Indicates whether the playlist has unsaved changes.
	/// </summary>
	[AlsoNotify(nameof(CanSave))]
	public partial bool IsDirty { get; private set; }

	/// <summary>
	/// Indicates whether the view model is busy performing a long-running operation.
	/// </summary>
	[AlsoNotify(nameof(CanSave))]
	public partial bool IsBusy { get; private set; }

	/// <summary>
	/// Gets the reason why the playlist cannot be saved, <see langword="null"/> if it is valid.
	/// </summary>
	public string? ValidationMessage
	{
		get
		{
			if (Name.IsNullOrWhiteSpace())
				return Resources.PlaylistNameRequired;

			int entriesWithoutUrl = Entries.Count(entry => entry.FilePath.IsNullOrWhiteSpace());
			return entriesWithoutUrl > 0
				? Resources.PlaylistEntriesWithoutUrl.FormatMessage(entriesWithoutUrl)
				: null;
		}
	}

	/// <summary>
	/// Indicates whether the playlist can be saved as it is.
	/// </summary>
	public bool IsValid
		=> ValidationMessage is null;

	/// <summary>
	/// Indicates whether there are valid, unsaved changes to a stored playlist.
	/// </summary>
	public bool CanSave
		=> HasPlaylist && !IsBusy && IsDirty && IsValid;

	/// <summary>
	/// Loads a stored playlist into the editor.
	/// </summary>
	/// <param name="id">The identifier of the stored playlist.</param>
	/// <param name="name">The name of the playlist.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns><see langword="true"/> if the playlist was loaded; <see langword="false"/> if it does not exist.</returns>
	public async Task<bool> LoadAsync(int id, string name, CancellationToken cancellationToken = default)
	{
		IsBusy = true;

		try
		{
			IPlaylist? playlist = await _playlistService
				.LoadAsync(id, cancellationToken)
				.ConfigureAwait(true);

			if (playlist is null)
			{
				Clear();
				return false;
			}

			SuppressDirtyTracking(() =>
			{
				PlaylistId = id;
				Name = name;
				UrlTvg = playlist.UrlTvg ?? string.Empty;
				Cache = playlist.Cache;
				Deinterlace = playlist.Deinterlace;
				Refresh = playlist.Refresh;
				_additionalAttributes = playlist.AdditionalAttributes;

				ClearEntries();
				foreach (EntryModel entry in playlist.Entries)
					Entries.Add(new EntryModel(entry));
				Select(Entries.Take(1));
			});

			await RefreshCachedLogoPathsAsync(cancellationToken).ConfigureAwait(true);

			IsDirty = false;
			RaiseValidationChanged();

			return true;
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Closes the playlist, the editor is empty afterwards.
	/// </summary>
	public void Clear()
	{
		SuppressDirtyTracking(() =>
		{
			PlaylistId = null;
			Name = string.Empty;
			UrlTvg = string.Empty;
			Cache = 0;
			Deinterlace = Deinterlace.None;
			Refresh = 0;
			_additionalAttributes = null;
			ClearEntries();
			Select([]);
		});
		IsDirty = false;
		RaiseValidationChanged();
	}

	/// <summary>
	/// Saves the name, header and entries to the stored playlist.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns><see langword="true"/> if saved; <see langword="false"/> if no playlist is open, it is invalid or no longer exists.</returns>
	public async Task<bool> SaveAsync(CancellationToken cancellationToken = default)
	{
		if (PlaylistId is not int id || !IsValid)
			return false;

		IsBusy = true;

		try
		{
			bool updated = await _playlistService
				.UpdateAsync(id, Name, CreateSnapshot(), cancellationToken)
				.ConfigureAwait(true);

			if (updated)
				IsDirty = false;

			return updated;
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Stores the remote logos of the open playlist as custom logos and loads the playlist again, so
	/// the entries show the stored files.
	/// </summary>
	/// <remarks>
	/// The stored version is changed, so unsaved changes are to be saved before.
	/// </remarks>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The number of stored logos and the number of distinct remote logos.</returns>
	public async Task<(int Stored, int Total)> StoreRemoteLogosAsync(CancellationToken cancellationToken = default)
	{
		if (PlaylistId is not int id)
			return (0, 0);

		(int Stored, int Total) result;
		IsBusy = true;

		try
		{
			result = await _playlistService
				.StoreRemoteLogosAsync(id, cancellationToken)
				.ConfigureAwait(true);
		}
		finally
		{
			IsBusy = false;
		}

		if (result.Stored > 0)
			_ = await LoadAsync(id, Name, cancellationToken).ConfigureAwait(true);

		return result;
	}

	/// <summary>
	/// Appends the entries of an M3U file to the open playlist.
	/// </summary>
	/// <param name="filePath">The path of the M3U file to merge.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The number of appended entries.</returns>
	public async Task<int> MergeFileAsync(string filePath, CancellationToken cancellationToken = default)
	{
		if (!HasPlaylist || filePath.IsNullOrWhiteSpace())
			return 0;

		IsBusy = true;
		int appended = 0;

		try
		{
			IPlaylist? playlist = await _fileService
				.LoadAsync(filePath, cancellationToken)
				.ConfigureAwait(true);

			if (playlist is null)
				return 0;

			foreach (EntryModel entry in playlist.Entries)
			{
				Entries.Add(new EntryModel(entry));
				appended++;
			}
		}
		finally
		{
			IsBusy = false;
		}

		// Changes made while busy are not tracked, so the merge marks the playlist itself.
		if (appended > 0)
			MarkDirty();

		return appended;
	}

	/// <summary>
	/// Adds a new blank entry to the playlist.
	/// </summary>
	public void AddEntry()
	{
		EntryModel entry = new("New Channel", string.Empty);
		Entries.Add(entry);
		Select([entry]);
	}

	/// <summary>
	/// Appends entries to the open playlist, e.g. channels picked from the catalog.
	/// </summary>
	/// <param name="entries">The entries to append.</param>
	/// <returns>The number of appended entries.</returns>
	public int AddEntries(IEnumerable<EntryModel> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		if (!HasPlaylist)
			return 0;

		int appended = 0;
		foreach (EntryModel entry in entries)
		{
			Entries.Add(entry);
			Select([entry]);
			appended++;
		}

		return appended;
	}

	/// <summary>
	/// Duplicates the selected entry.
	/// </summary>
	public void DuplicateSelectedEntry()
	{
		if (SelectedEntry is null)
			return;

		EntryModel duplicate = new(SelectedEntry);
		int insertIndex = Math.Max(0, Entries.IndexOf(SelectedEntry) + 1);
		Entries.Insert(insertIndex, duplicate);
		Select([duplicate]);
	}

	/// <summary>
	/// Takes the entries the view selects, several of them are edited together.
	/// </summary>
	/// <remarks>
	/// The view owns <see cref="SelectedEntry"/> through its binding, so it is not changed here.
	/// </remarks>
	/// <param name="entries">The selected entries.</param>
	public void SelectEntries(IEnumerable<IEntry> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		HashSet<IEntry> selected = [.. entries];
		_selectedEntries = [.. Entries.Where(selected.Contains)];

		if (IsMultiSelection)
		{
			foreach (BulkEditFieldViewModel field in GetBulkFields())
				field.Load(_selectedEntries);
			foreach (BulkEditFlagViewModel flag in GetBulkFlags())
				flag.Load(_selectedEntries);
			BulkAttributeName = string.Empty;
			BulkAttributeValue = string.Empty;
		}

		RaisePropertyChanged(nameof(SelectedEntries), nameof(IsMultiSelection), nameof(SelectedEntryVisible));
	}

	/// <summary>
	/// Writes the changed fields, and the additional attribute if one is named, to every selected entry.
	/// </summary>
	/// <remarks>
	/// Untouched fields keep the value of each entry, the other additional attributes and the
	/// directives stay as they are.
	/// </remarks>
	public void ApplyBulkEdit()
	{
		List<IEntry> selection = GetSelection();
		if (selection.Count == 0)
			return;

		string key = BulkAttributeName.Trim();
		if (key.Length > 0 && !SerializerService.IsAdditionalAttributeKey(key))
		{
			_eventService.Publish(new ErrorOccuredEvent(Resources.InvalidAttributeName.FormatMessage(key)));
			return;
		}

		foreach (BulkEditFieldViewModel field in GetBulkFields())
			field.Apply(selection);
		foreach (BulkEditFlagViewModel flag in GetBulkFlags())
			flag.Apply(selection);

		if (key.Length > 0)
		{
			string? value = BulkAttributeValue.Length > 0 ? BulkAttributeValue : null;

			foreach (IEntry entry in selection)
				entry.Metadata.AdditionalAttributes = SerializerService.SetAttribute(entry.Metadata.AdditionalAttributes, key, value);
		}

		SelectEntries(selection);
	}

	/// <summary>
	/// Removes the selected entries, after a confirmation if there are several.
	/// </summary>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task RemoveSelectedEntriesAsync()
	{
		List<IEntry> selection = GetSelection();
		if (selection.Count == 0)
			return;

		if (selection.Count > 1)
		{
			NotificationResult result = await _notificationService
				.ShowQuestionAsync(Resources.RemoveEntriesQuestion.FormatMessage(selection.Count))
				.ConfigureAwait(true);

			if (result is not NotificationResult.Yes)
				return;
		}

		int index = Entries.IndexOf(selection[0]);
		foreach (IEntry entry in selection)
			_ = Entries.Remove(entry);

		Select(Entries.Count > 0 ? [Entries[Math.Min(index, Entries.Count - 1)]] : []);
	}

	/// <summary>
	/// Moves the selected entries within the list as one block, unless the view is sorted.
	/// </summary>
	/// <param name="direction">-1 for up, +1 for down.</param>
	public void MoveSelectedEntries(int direction)
	{
		List<IEntry> selection = GetSelection();
		if (selection.Count == 0 || direction == 0)
			return;

		MoveSelectionTo(selection, Entries.IndexOf(selection[0]) + direction);
	}

	/// <summary>
	/// Moves the selected entries as one block to <see cref="MoveTargetPosition"/>, unless the view is sorted.
	/// </summary>
	public void MoveSelectedEntriesToTarget()
	{
		List<IEntry> selection = GetSelection();
		if (selection.Count == 0)
			return;

		MoveSelectionTo(selection, MoveTargetPosition - 1);
	}

	/// <summary>
	/// Creates the playlist as it is currently edited.
	/// </summary>
	/// <returns>A copy of the header and the entries.</returns>
	public IPlaylist CreateSnapshot()
	{
		List<EntryModel> snapshotEntries = Entries
			.Select(entry => entry is EntryModel model ? new EntryModel(model) : new EntryModel(entry))
			.ToList();

		PlaylistModel header = new()
		{
			UrlTvg = UrlTvg.IsNullOrWhiteSpace() ? null : UrlTvg,
			Cache = Cache,
			Deinterlace = Deinterlace,
			Refresh = Refresh,
			AdditionalAttributes = _additionalAttributes
		};

		return new PlaylistModel(header, snapshotEntries);
	}

	/// <summary>
	/// Assigns an image file from disk as the logo of the selected entry.
	/// </summary>
	/// <remarks>
	/// Covers a channel the catalog knows no logo for, e.g. a stream from the local network.
	/// </remarks>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task BrowseLogoAsync()
	{
		if (SelectedEntry is not { } entry)
			return;

		try
		{
			string? filePath = await _fileDialogService
				.ShowOpenFileDialogAsync(LogoOverviewViewModel.ImageFilter, Resources.LogoBrowseTitle)
				.ConfigureAwait(true);

			if (filePath is null)
				return;

			entry.Metadata.TvgLogo = filePath;
			RaisePropertyChanged(nameof(SelectedEntryLogoPath), nameof(SelectedEntryLogo));
		}
		catch (Exception exception)
		{
			_eventService.Publish(new ErrorOccuredEvent(Resources.LogoOperationFailed, exception));
		}
	}

	/// <summary>
	/// Copies the logo of the selected entry, the cached file if there is one and the value itself
	/// otherwise.
	/// </summary>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task CopyLogoPathAsync()
	{
		string? path = SelectedEntryLogoPath ?? SelectedEntry?.Metadata.TvgLogo;

		if (path is null)
			return;

		try
		{
			_ = await _clipboardService
				.SetTextAsync(path)
				.ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_eventService.Publish(new ErrorOccuredEvent(Resources.LogoOperationFailed, exception));
		}
	}

	/// <summary>
	/// Reads which logos are cached, so an entry can show the file its logo stands for.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	private async Task RefreshCachedLogoPathsAsync(CancellationToken cancellationToken)
	{
		_pathsByUrl = await _logoService
			.GetPathsByUrlAsync(cancellationToken)
			.ConfigureAwait(true) ?? new Dictionary<string, string>();

		RaisePropertyChanged(nameof(SelectedEntryLogoPath), nameof(SelectedEntryLogo));
	}

	/// <summary>
	/// Reads the cached file a logo value stands for: the file of its URL, or the value itself when
	/// it already is a path.
	/// </summary>
	private string? ResolveCachedPath(string? logo)
	{
		if (string.IsNullOrWhiteSpace(logo))
			return null;

		if (_pathsByUrl.TryGetValue(logo, out string? path))
			return path;

		return Uri.TryCreate(logo, UriKind.Absolute, out Uri? uri) && !uri.IsFile ? null : logo;
	}

	partial void OnNameChanged(string value)
		=> MarkDirty();

	partial void OnUrlTvgChanged(string value)
		=> MarkDirty();

	partial void OnCacheChanged(int value)
		=> MarkDirty();

	partial void OnDeinterlaceChanged(Deinterlace value)
		=> MarkDirty();

	partial void OnRefreshChanged(int value)
		=> MarkDirty();

	private void OnEntriesCollectionChanged(NotifyCollectionChangedEventArgs e)
	{
		if (e.OldItems is not null)
			foreach (IEntry entry in e.OldItems.OfType<IEntry>())
				Detach(entry);

		if (e.NewItems is not null)
			foreach (IEntry entry in e.NewItems.OfType<IEntry>())
				Attach(entry);

		MarkDirty();
	}

	private void Attach(IEntry entry)
	{
		if (entry is INotifyPropertyChanged notifyingEntry)
			notifyingEntry.PropertyChanged += OnEntryPropertyChanged;
		if (entry.Metadata is INotifyPropertyChanged notifyingMetadata)
			notifyingMetadata.PropertyChanged += OnEntryPropertyChanged;
	}

	private void Detach(IEntry entry)
	{
		if (entry is INotifyPropertyChanged notifyingEntry)
			notifyingEntry.PropertyChanged -= OnEntryPropertyChanged;
		if (entry.Metadata is INotifyPropertyChanged notifyingMetadata)
			notifyingMetadata.PropertyChanged -= OnEntryPropertyChanged;
	}

	private void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(IMetadata.TvgLogo))
			RaisePropertyChanged(nameof(SelectedEntryLogoPath), nameof(SelectedEntryLogo));

		MarkDirty();
	}

	/// <summary>
	/// Gets the entries an action works on, in playlist order: the selected ones if the current
	/// entry is one of them, the current entry alone otherwise.
	/// </summary>
	private List<IEntry> GetSelection()
	{
		if (SelectedEntry is null)
			return [];

		return _selectedEntries.Contains(SelectedEntry)
			? [.. _selectedEntries]
			: [SelectedEntry];
	}

	private void MoveSelectionTo(List<IEntry> selection, int start)
	{
		if (!CanReorderEntries)
			return;

		start = Math.Clamp(start, 0, Entries.Count - selection.Count);
		if (selection.Select(Entries.IndexOf).SequenceEqual(Enumerable.Range(start, selection.Count)))
			return;

		// Remove and insert instead of Move, not every view (e.g. the Avalonia DataGrid) handles move notifications.
		// Removing an entry may clear the selection of a bound view, so the block is selected again afterwards.
		foreach (IEntry entry in selection)
			_ = Entries.Remove(entry);

		for (int i = 0; i < selection.Count; i++)
			Entries.Insert(start + i, selection[i]);

		Select(selection);
	}

	private void Select(IEnumerable<IEntry> entries)
	{
		List<IEntry> selection = [.. entries];
		SelectedEntry = selection.FirstOrDefault();
		SelectEntries(selection);
	}

	private BulkEditFieldViewModel[] GetBulkFields()
		=> [BulkTitle, BulkTvgId, BulkTvgName, BulkTvgLogo, BulkGroupId, BulkGroupTitle];

	private BulkEditFlagViewModel[] GetBulkFlags()
		=> [BulkCensored, BulkRadio];

	private void ClearEntries()
	{
		// Clear raises a reset without the removed items, so detach the handlers first.
		foreach (IEntry entry in Entries)
			Detach(entry);

		Entries.Clear();
	}

	private void MarkDirty()
	{
		if (!IsBusy && !_suppressDirtyTracking)
		{
			IsDirty = true;
			RaiseValidationChanged();
		}
	}

	private void RaiseValidationChanged()
	{
		RaisePropertyChanged(nameof(ValidationMessage));
		RaisePropertyChanged(nameof(IsValid));
		RaisePropertyChanged(nameof(CanSave));
	}

	private void SuppressDirtyTracking(Action action)
	{
		_suppressDirtyTracking = !_suppressDirtyTracking;
		try
		{
			action();
		}
		finally
		{
			_suppressDirtyTracking = !_suppressDirtyTracking;
		}
	}
}