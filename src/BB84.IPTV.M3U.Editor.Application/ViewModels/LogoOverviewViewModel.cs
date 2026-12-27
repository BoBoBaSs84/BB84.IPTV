// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Collections.ObjectModel;

using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Presentation.Services;
using BB84.IPTV.M3U.Editor.Application.Contracts.Queries;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Extensions;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the logo screen: which logos the catalog knows, which of them are downloaded, and
/// which one an entry of a playlist carries.
/// </summary>
/// <remarks>
/// The screen searches every logo of the catalog, not only the one that is picked per channel, so a
/// logo of another feed, format or tag can be looked at, downloaded and assigned. An assignment
/// writes the URL or the cached file into the <c>tvg-logo</c> of the entry; the playlist is written
/// to the database when it is saved.
/// </remarks>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class LogoOverviewViewModel : ViewModelBase, INavigateable, IDisposable
{
	/// <summary>
	/// The file type filter of a logo that is picked from disk.
	/// </summary>
	public const string ImageFilter = "Image Files (*.png;*.jpg;*.jpeg;*.webp;*.gif;*.svg)|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.svg|All Files (*.*)|*.*";

	/// <summary>
	/// The number of logos that are shown at once.
	/// </summary>
	private const int LogoPageSize = PagedQuery.MinPageSize;

	private readonly ILogoService _logoService;
	private readonly IPlaylistService _playlistService;
	private readonly IFileDialogService _fileDialogService;
	private readonly IClipboardService _clipboardService;
	private readonly INotificationService _notificationService;
	private readonly IEventService _eventService;
	private IReadOnlyDictionary<string, string> _pathsByUrl = new Dictionary<string, string>();
	private CancellationTokenSource? _loadTokenSource;
	private IPlaylist? _playlist;
	private bool _loading;
	private bool _savedElsewhere;

	/// <summary>
	/// Initializes a new instance of the <see cref="LogoOverviewViewModel"/> class.
	/// </summary>
	/// <param name="logoService">The service that searches and downloads the logos.</param>
	/// <param name="playlistService">The service that loads and saves stored playlists.</param>
	/// <param name="fileDialogService">The service that shows file dialogs.</param>
	/// <param name="clipboardService">The service that copies a path to the clipboard.</param>
	/// <param name="notificationService">The service that asks before a newer version is overwritten.</param>
	/// <param name="eventService">The service that publishes status and error events.</param>
	public LogoOverviewViewModel(
		ILogoService logoService,
		IPlaylistService playlistService,
		IFileDialogService fileDialogService,
		IClipboardService clipboardService,
		INotificationService notificationService,
		IEventService eventService)
	{
		_logoService = logoService;
		_playlistService = playlistService;
		_fileDialogService = fileDialogService;
		_clipboardService = clipboardService;
		_notificationService = notificationService;
		_eventService = eventService;
		_searchText = string.Empty;
		_pageNumber = 1;
		_statusMessage = string.Empty;
		_entriesStatusMessage = string.Empty;
		_onlySelectedChannel = true;

		// The commands depend on the selection and the rows, the UI only re-queries them when told so.
		PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		Entries.CollectionChanged += (s, e) => RaiseCommandStatesChanged();
		Logos.CollectionChanged += (s, e) => RaiseCommandStatesChanged();
		_eventService.Subscribe<PlaylistSavedEvent>(OnPlaylistSaved);
	}

	/// <summary>
	/// Gets the stored playlists to pick from.
	/// </summary>
	public ObservableCollection<PlaylistItemViewModel> Playlists { get; } = [];

	/// <summary>
	/// Gets the entries of the selected playlist and the logo each of them carries.
	/// </summary>
	public ObservableCollection<LogoAssignmentViewModel> Entries { get; } = [];

	/// <summary>
	/// Gets the logos of the current page.
	/// </summary>
	public ObservableCollection<LogoOptionResponse> Logos { get; } = [];

	/// <summary>
	/// Gets or sets the playlist whose entries the logos are assigned to.
	/// </summary>
	public partial PlaylistItemViewModel? SelectedPlaylist { get; set; }

	partial void OnSelectedPlaylistChanged(PlaylistItemViewModel? value)
	{
		// A load of its own picks the playlist up, so it is not read twice.
		if (!_loading)
			_ = LoadEntriesAndReportAsync();
	}

	/// <summary>
	/// Gets or sets the entry a logo is assigned to.
	/// </summary>
	[AlsoNotify(nameof(CanAssign), nameof(CanAssignLocalPath))]
	public partial LogoAssignmentViewModel? SelectedEntry { get; set; }

	partial void OnSelectedEntryChanged(LogoAssignmentViewModel? value)
	{
		// The logos of the channel of the entry are the ones that are looked for next.
		if (OnlySelectedChannel && !_loading)
			_ = LoadLogosAndReportAsync(1);
	}

	/// <summary>
	/// Gets or sets the logo that is assigned, downloaded or copied.
	/// </summary>
	[AlsoNotify(nameof(CanAssign), nameof(CanAssignLocalPath))]
	public partial LogoOptionResponse? SelectedLogo { get; set; }

	/// <summary>
	/// Gets or sets the text a logo must hold, in its channel, name, feed, format, URL or path.
	/// </summary>
	public partial string SearchText { get; set; }

	/// <summary>
	/// Gets or sets which logos the search covers, by what the cache holds for them.
	/// </summary>
	public partial LogoCacheFilter CacheState { get; set; }

	partial void OnCacheStateChanged(LogoCacheFilter value)
		=> _ = LoadLogosAndReportAsync(1);

	/// <summary>
	/// Gets or sets a value indicating whether the search is limited to the channel of the selected
	/// entry.
	/// </summary>
	public partial bool OnlySelectedChannel { get; set; }

	partial void OnOnlySelectedChannelChanged(bool value)
		=> _ = LoadLogosAndReportAsync(1);

	/// <summary>
	/// Gets or sets a value indicating whether an assignment covers every entry that carries the
	/// <c>tvg-id</c> of the selected one.
	/// </summary>
	/// <remarks>
	/// A playlist often holds the same channel more than once, e.g. in several groups, and those
	/// entries are meant to show the same logo.
	/// </remarks>
	public partial bool ApplyToWholeChannel { get; set; }

	/// <summary>
	/// Gets the number of the page that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int PageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the logos of the search have.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int TotalPages { get; private set; }

	/// <summary>
	/// Gets the number of logos the search found.
	/// </summary>
	public partial int TotalCount { get; private set; }

	/// <summary>
	/// Indicates whether a page of logos comes before the one that is shown.
	/// </summary>
	public bool HasPreviousPage
		=> PageNumber > 1;

	/// <summary>
	/// Indicates whether a page of logos comes after the one that is shown.
	/// </summary>
	public bool HasNextPage
		=> PageNumber < TotalPages;

	/// <summary>
	/// Indicates whether the view model is busy performing a long-running operation.
	/// </summary>
	public partial bool IsBusy { get; private set; }

	/// <summary>
	/// Indicates whether a logo was assigned that is not saved yet.
	/// </summary>
	[AlsoNotify(nameof(CanSave))]
	public partial bool IsDirty { get; private set; }

	/// <summary>
	/// Indicates whether a logo can be assigned to the selected entry.
	/// </summary>
	public bool CanAssign
		=> SelectedEntry is not null && SelectedLogo is not null;

	/// <summary>
	/// Indicates whether the cached file of the selected logo can be assigned, which needs the file
	/// to be there.
	/// </summary>
	public bool CanAssignLocalPath
		=> CanAssign && SelectedLogo!.IsCached;

	/// <summary>
	/// Indicates whether there are unsaved assignments.
	/// </summary>
	public bool CanSave
		=> SelectedPlaylist is not null && IsDirty;

	/// <summary>
	/// Gets what the result shows, e.g. which page of how many logos.
	/// </summary>
	public partial string StatusMessage { get; private set; }

	/// <summary>
	/// Gets what the entries of the playlist show, e.g. how many of them carry a logo.
	/// </summary>
	public partial string EntriesStatusMessage { get; private set; }

	[ActionCommand(CanExecute = nameof(CanSearch), ExceptionHandler = nameof(OnError))]
	private Task SearchAsync()
		=> LoadLogosAsync(1);

	private bool CanSearch
		=> !IsBusy;

	[ActionCommand(CanExecute = nameof(CanPreviousPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousPageAsync()
		=> LoadLogosAsync(PageNumber - 1);

	private bool CanPreviousPage
		=> !IsBusy && HasPreviousPage;

	[ActionCommand(CanExecute = nameof(CanNextPage), ExceptionHandler = nameof(OnError))]
	private Task NextPageAsync()
		=> LoadLogosAsync(PageNumber + 1);

	private bool CanNextPage
		=> !IsBusy && HasNextPage;

	[ActionCommand(CanExecute = nameof(CanReloadPlaylists), ExceptionHandler = nameof(OnError))]
	private Task ReloadPlaylistsAsync()
		=> LoadPlaylistsAsync();

	private bool CanReloadPlaylists
		=> !IsBusy;

	private bool CanDownloadLogo
		=> !IsBusy && SelectedLogo is { IsCustom: false };

	private bool CanDeleteCustomLogo
		=> !IsBusy && SelectedLogo is { IsCustom: true };

	private bool CanBrowseFile
		=> !IsBusy && SelectedEntry is not null;

	[ActionCommand(CanExecute = nameof(CanCopyUrl), ExceptionHandler = nameof(OnError))]
	private Task CopyUrlAsync()
		=> CopyAsync(SelectedLogo?.Url);

	private bool CanCopyUrl
		=> SelectedLogo is not null;

	[ActionCommand(CanExecute = nameof(CanCopyLocalPath), ExceptionHandler = nameof(OnError))]
	private Task CopyLocalPathAsync()
		=> CopyAsync(SelectedLogo?.LocalPath);

	private bool CanCopyLocalPath
		=> SelectedLogo?.LocalPath is not null;

	[ActionCommand(Name = "SaveCommand", CanExecute = nameof(CanSaveCommand), ExceptionHandler = nameof(OnError))]
	private Task RunSaveAsync()
		=> SaveAsync();

	private bool CanSaveCommand
		=> !IsBusy && CanSave;

	[ActionCommand(CanExecute = nameof(CanAssignUrl))]
	private void AssignUrl()
		=> Assign(SelectedLogo?.Url);

	private bool CanAssignUrl
		=> !IsBusy && CanAssign;

	[ActionCommand(CanExecute = nameof(CanAssignLocalPathCommand))]
	private void AssignLocalPath()
		=> Assign(SelectedLogo?.LocalPath);

	private bool CanAssignLocalPathCommand
		=> !IsBusy && CanAssignLocalPath;

	[ActionCommand(CanExecute = nameof(CanClearLogo))]
	private void ClearLogo()
		=> Assign(null);

	private bool CanClearLogo
		=> !IsBusy && SelectedEntry is not null;

	/// <summary>
	/// Loads the playlists and the first page of logos, and reports a failure instead of throwing.
	/// </summary>
	/// <remarks>
	/// Runs whenever the screen is shown, so unsaved assignments are kept instead of loaded over.
	/// </remarks>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAndReportAsync()
	{
		try
		{
			if (!IsDirty)
			{
				await LoadWhileSuppressingAsync(async () =>
				{
					await LoadPlaylistsAsync().ConfigureAwait(true);
					await LoadEntriesAsync().ConfigureAwait(true);
				}).ConfigureAwait(true);
			}

			await LoadLogosAsync(1).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Loads the stored playlists, the one that was selected stays selected if it is still there.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadPlaylistsAsync(CancellationToken cancellationToken = default)
	{
		IsBusy = true;

		try
		{
			IPagedList<PlaylistSummaryResponse> playlists = await _playlistService
				.GetPlaylistsAsync(new PlaylistSearchQuery(), cancellationToken)
				.ConfigureAwait(true);

			int? selectedId = SelectedPlaylist?.Id;
			Playlists.Clear();

			foreach (PlaylistSummaryResponse playlist in playlists)
				Playlists.Add(new PlaylistItemViewModel(playlist));

			SelectedPlaylist = Playlists.FirstOrDefault(playlist => playlist.Id == selectedId)
				?? Playlists.FirstOrDefault();
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Loads the entries of the selected playlist, which is what a logo is assigned to.
	/// </summary>
	/// <remarks>
	/// The playlist is kept as it was loaded, so the assignments of the screen are written to the
	/// database when it is saved.
	/// </remarks>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadEntriesAsync(CancellationToken cancellationToken = default)
	{
		SelectedEntry = null;
		ClearEntries();
		_playlist = null;
		_savedElsewhere = false;
		IsDirty = false;

		if (SelectedPlaylist is not { } playlist)
		{
			EntriesStatusMessage = string.Empty;
			return;
		}

		IsBusy = true;

		try
		{
			_playlist = await _playlistService
				.LoadAsync(playlist.Id, cancellationToken)
				.ConfigureAwait(true);

			await RefreshCachedPathsAsync().ConfigureAwait(true);

			if (_playlist is not null)
			{
				foreach (IEntry entry in _playlist.Entries)
					Entries.Add(CreateRow(entry));
			}

			SelectedEntry = Entries.FirstOrDefault();
			RaiseEntriesStatusChanged();
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Loads one page of the logos the search finds.
	/// </summary>
	/// <remarks>
	/// A search that is still running is cancelled, so the result of the newest one is shown.
	/// </remarks>
	/// <param name="pageNumber">The page to show, the first page is page one.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadLogosAsync(int pageNumber)
	{
		CancellationTokenSource tokenSource = new();
		CancellationTokenSource? previous = Interlocked.Exchange(ref _loadTokenSource, tokenSource);

		if (previous is not null)
		{
			await previous.CancelAsync().ConfigureAwait(true);
			previous.Dispose();
		}

		IsBusy = true;

		try
		{
			IPagedList<LogoOptionResponse> logos = await _logoService
				.SearchLogosAsync(
					new LogoSearchQuery
					{
						SearchText = SearchText,
						Channel = OnlySelectedChannel ? SelectedEntry?.Channel : null,
						CacheState = CacheState,
						PageNumber = pageNumber,
						PageSize = LogoPageSize
					},
					tokenSource.Token)
				.ConfigureAwait(true);

			LogoOptionResponse? selected = SelectedLogo;
			Logos.Clear();

			foreach (LogoOptionResponse logo in logos)
				Logos.Add(logo);

			// A custom logo has no row of its own, its file is what names it.
			SelectedLogo = Logos.FirstOrDefault(logo => selected is not null && logo.IsCustom == selected.IsCustom
				&& (logo.IsCustom ? logo.LocalPath == selected.LocalPath : logo.Id == selected.Id));

			PageNumber = logos.MetaData.CurrentPage;
			TotalPages = logos.MetaData.TotalPages;
			TotalCount = logos.MetaData.TotalCount;
			StatusMessage = TotalCount is 0
				? Resources.LogoSearchNoResult
				: Resources.LogoPageStatus.FormatMessage(PageNumber, TotalPages, TotalCount);
		}
		catch (OperationCanceledException)
		{
			// A newer search took over, its result is the one that counts.
		}
		finally
		{
			IsBusy = false;

			// Nothing is cancelled any more, unless a newer search already took the field over.
			if (Interlocked.CompareExchange(ref _loadTokenSource, null, tokenSource) == tokenSource)
				tokenSource.Dispose();
		}
	}

	/// <summary>
	/// Saves the assignments to the stored playlist.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task SaveAsync(CancellationToken cancellationToken = default)
	{
		if (SelectedPlaylist is not { } playlist || _playlist is null)
			return;

		if (_savedElsewhere)
		{
			NotificationResult result = await _notificationService
				.ShowQuestionAsync(Resources.PlaylistOverwriteQuestion.FormatMessage(playlist.Name))
				.ConfigureAwait(true);

			if (result is not NotificationResult.Yes)
				return;
		}

		IsBusy = true;

		try
		{
			bool saved = await _playlistService
				.UpdateAsync(playlist.Id, playlist.Name, _playlist, cancellationToken)
				.ConfigureAwait(true);

			if (!saved)
			{
				StatusMessage = Resources.LogoPlaylistGone;
				return;
			}

			IsDirty = false;
			_savedElsewhere = false;
			playlist.Update(playlist.Name, Entries.Count);
			StatusMessage = Resources.LogoPlaylistSaved.FormatMessage(playlist.Name);
			PublishStatus(StatusMessage);
			_eventService.Publish(new PlaylistSavedEvent(this, playlist.Id, playlist.Name, playlist.EntryCount));
		}
		finally
		{
			IsBusy = false;
		}
	}

	private void OnPlaylistSaved(PlaylistSavedEvent e)
	{
		if (!ReferenceEquals(e.Source, this))
			Invoke(() => ApplySavedElsewhere(e));
	}

	/// <summary>
	/// Shows the version another screen saved, unless there are unsaved assignments: they are kept,
	/// and the next save asks before it overwrites the stored version.
	/// </summary>
	private void ApplySavedElsewhere(PlaylistSavedEvent e)
	{
		// The name is written with the logos, so an old one would undo a rename.
		Playlists.FirstOrDefault(playlist => playlist.Id == e.PlaylistId)?.Update(e.Name, e.EntryCount);

		if (SelectedPlaylist?.Id != e.PlaylistId)
			return;

		_savedElsewhere = true;

		if (!IsDirty)
			_ = LoadEntriesAndReportAsync();
	}

	/// <summary>
	/// Releases what a search that is still running needs.
	/// </summary>
	public void Dispose()
	{
		CancellationTokenSource? tokenSource = Interlocked.Exchange(ref _loadTokenSource, null);

		tokenSource?.Dispose();
	}

	/// <summary>
	/// Writes a logo into the selected entry, and into every entry of the same <c>tvg-id</c> if that
	/// is asked for.
	/// </summary>
	/// <param name="logo">The URL or the path to assign, <see langword="null"/> clears the logo.</param>
	private void Assign(string? logo)
	{
		if (SelectedEntry is not { } entry)
			return;

		List<LogoAssignmentViewModel> rows = ApplyToWholeChannel && entry.TvgId is { Length: > 0 } tvgId
			? [.. Entries.Where(row => string.Equals(row.TvgId, tvgId, StringComparison.OrdinalIgnoreCase))]
			: [entry];

		foreach (LogoAssignmentViewModel row in rows)
			row.Logo = logo;

		StatusMessage = Resources.LogoAssigned.FormatMessage(rows.Count);
	}

	/// <summary>
	/// Downloads the selected logo and shows the page again, so the row knows its file.
	/// </summary>
	[ActionCommand(CanExecute = nameof(CanDownloadLogo), ExceptionHandler = nameof(OnError))]
	private async Task DownloadLogoAsync()
	{
		if (SelectedLogo is not { } logo)
			return;

		IsBusy = true;

		try
		{
			string? path = await _logoService
				.CacheLogoAsync(logo.Id)
				.ConfigureAwait(true);

			StatusMessage = path is null ? Resources.LogoNotDownloaded : Resources.LogoDownloaded;
			PublishStatus(StatusMessage);
		}
		finally
		{
			IsBusy = false;
		}

		await RefreshCachedPathsAsync().ConfigureAwait(true);
		await LoadLogosAsync(PageNumber).ConfigureAwait(true);
	}

	/// <summary>
	/// Deletes the selected custom logo after a confirmation and shows the page again.
	/// </summary>
	[ActionCommand(CanExecute = nameof(CanDeleteCustomLogo), ExceptionHandler = nameof(OnError))]
	private async Task DeleteCustomLogoAsync()
	{
		if (SelectedLogo is not { IsCustom: true, LocalPath: { } path })
			return;

		int uses = await _logoService
			.CountCustomLogoUsesAsync(path)
			.ConfigureAwait(true);

		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.DeleteCustomLogoQuestion.FormatMessage(path, uses))
			.ConfigureAwait(true);

		if (result is not NotificationResult.Yes)
			return;

		if (_logoService.DeleteCustomLogo(path))
			PublishStatus(Resources.CustomLogoDeleted.FormatMessage(path));

		await LoadLogosAsync(PageNumber).ConfigureAwait(true);
	}

	/// <summary>
	/// Assigns an image from disk, e.g. a logo of a channel the catalog does not know.
	/// </summary>
	[ActionCommand(CanExecute = nameof(CanBrowseFile), ExceptionHandler = nameof(OnError))]
	private async Task BrowseFileAsync()
	{
		string? filePath = await _fileDialogService
			.ShowOpenFileDialogAsync(ImageFilter, Resources.LogoBrowseTitle)
			.ConfigureAwait(true);

		if (filePath is null)
			return;

		Assign(filePath);
	}

	/// <summary>
	/// Copies a path to the clipboard and reports what was copied.
	/// </summary>
	private async Task CopyAsync(string? text)
	{
		if (text is not null && await _clipboardService.SetTextAsync(text).ConfigureAwait(true))
			PublishStatus(Resources.LogoPathCopied.FormatMessage(text));
	}

	/// <summary>
	/// Reads which logos are cached, so an entry can show the file its logo stands for.
	/// </summary>
	private async Task RefreshCachedPathsAsync()
	{
		_pathsByUrl = await _logoService
			.GetPathsByUrlAsync()
			.ConfigureAwait(true) ?? new Dictionary<string, string>();

		foreach (LogoAssignmentViewModel row in Entries)
			row.LocalPath = ResolveCachedPath(row.Logo);
	}

	/// <summary>
	/// Creates the row of one entry, with the cached file its logo stands for.
	/// </summary>
	/// <remarks>
	/// The row is watched, because the logo of an entry is also edited in the table itself, which is
	/// as much an unsaved change as an assignment is.
	/// </remarks>
	private LogoAssignmentViewModel CreateRow(IEntry entry)
	{
		LogoAssignmentViewModel row = new(entry) { LocalPath = ResolveCachedPath(entry.Metadata.TvgLogo) };

		row.PropertyChanged += OnRowPropertyChanged;

		return row;
	}

	/// <summary>
	/// Drops the rows of the playlist that was open, with what watches them.
	/// </summary>
	private void ClearEntries()
	{
		// Clear raises a reset without the removed items, so detach the handlers first.
		foreach (LogoAssignmentViewModel row in Entries)
			row.PropertyChanged -= OnRowPropertyChanged;

		Entries.Clear();
	}

	/// <summary>
	/// Keeps the cached file and the counters of a row that was given another logo.
	/// </summary>
	private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName is not nameof(LogoAssignmentViewModel.Logo) || sender is not LogoAssignmentViewModel row)
			return;

		row.LocalPath = ResolveCachedPath(row.Logo);
		IsDirty = true;
		RaiseEntriesStatusChanged();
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

	private async Task LoadEntriesAndReportAsync()
	{
		try
		{
			await LoadWhileSuppressingAsync(() => LoadEntriesAsync()).ConfigureAwait(true);
			await LoadLogosAsync(1).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Runs a load that picks a playlist and an entry itself, without letting those picks start a
	/// search of their own.
	/// </summary>
	/// <remarks>
	/// The search belongs to the end of the load, where it knows the entry it is limited to. Without
	/// this, one load would read the logos several times and report a failure once per read.
	/// </remarks>
	private async Task LoadWhileSuppressingAsync(Func<Task> load)
	{
		_loading = true;

		try
		{
			await load().ConfigureAwait(true);
		}
		finally
		{
			_loading = false;
		}
	}

	private async Task LoadLogosAndReportAsync(int pageNumber)
	{
		try
		{
			await LoadLogosAsync(pageNumber).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	private void RaiseEntriesStatusChanged()
		=> EntriesStatusMessage = Entries.Count is 0
			? string.Empty
			: Resources.LogoEntriesStatus.FormatMessage(Entries.Count(entry => entry.HasLogo), Entries.Count);

	private void RaiseCommandStatesChanged()
	{
		_searchCommand?.RaiseCanExecuteChanged();
		_previousPageCommand?.RaiseCanExecuteChanged();
		_nextPageCommand?.RaiseCanExecuteChanged();
		_reloadPlaylistsCommand?.RaiseCanExecuteChanged();
		_downloadLogoCommand?.RaiseCanExecuteChanged();
		_deleteCustomLogoCommand?.RaiseCanExecuteChanged();
		_browseFileCommand?.RaiseCanExecuteChanged();
		_copyUrlCommand?.RaiseCanExecuteChanged();
		_copyLocalPathCommand?.RaiseCanExecuteChanged();
		_saveCommand?.RaiseCanExecuteChanged();
		_assignUrlCommand?.RaiseCanExecuteChanged();
		_assignLocalPathCommand?.RaiseCanExecuteChanged();
		_clearLogoCommand?.RaiseCanExecuteChanged();
	}

	private void PublishStatus(string message)
		=> _eventService.Publish(new DelayedStatusChangedEvent(message));

	private void OnError(Exception exception)
		=> _eventService.Publish(new ErrorOccuredEvent(Resources.LogoOperationFailed, exception));
}
