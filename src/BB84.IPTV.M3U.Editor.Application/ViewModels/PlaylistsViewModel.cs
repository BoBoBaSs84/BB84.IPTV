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
using BB84.IPTV.M3U.Editor.Domain.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the playlist screen: the list of stored playlists and the editor of the open one.
/// </summary>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class PlaylistsViewModel : ViewModelBase, INavigateable
{
	/// <summary>
	/// The file type filter for M3U playlists.
	/// </summary>
	public const string PlaylistFilter = "M3U Files (*.m3u;*.m3u8)|*.m3u;*.m3u8|All Files (*.*)|*.*";

	/// <summary>
	/// The number of playlists per page, more than anybody keeps, so the paging stays out of the way.
	/// </summary>
	public const int PageSize = PagedQuery.MaxPageSize;

	private readonly IPlaylistService _playlistService;
	private readonly IFileDialogService _fileDialogService;
	private readonly INotificationService _notificationService;
	private readonly INavigationService _navigationService;
	private readonly IEventService _eventService;
	private bool _savedElsewhere;

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaylistsViewModel"/> class.
	/// </summary>
	/// <param name="playlistService">The service that stores the playlists.</param>
	/// <param name="fileDialogService">The service that shows file dialogs.</param>
	/// <param name="notificationService">The service that shows messages and questions.</param>
	/// <param name="navigationService">The service that shows the playlist screen.</param>
	/// <param name="eventService">The service that publishes status and error events.</param>
	/// <param name="editor">The editor of the open playlist.</param>
	public PlaylistsViewModel(IPlaylistService playlistService, IFileDialogService fileDialogService, INotificationService notificationService, INavigationService navigationService, IEventService eventService, PlaylistViewModel editor)
	{
		_playlistService = playlistService;
		_fileDialogService = fileDialogService;
		_notificationService = notificationService;
		_navigationService = navigationService;
		_eventService = eventService;
		Editor = editor;
		_pageNumber = 1;

		// The commands depend on the editor state, the UI only re-queries them when told so.
		Editor.PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		_eventService.Subscribe<PlaylistSavedEvent>(OnPlaylistSaved);
	}

	/// <summary>
	/// Gets the editor of the open playlist.
	/// </summary>
	public PlaylistViewModel Editor { get; }

	/// <summary>
	/// Gets the stored playlists.
	/// </summary>
	public ObservableCollection<PlaylistItemViewModel> Playlists { get; } = [];

	/// <summary>
	/// Gets the playlist that is open in the editor, <see langword="null"/> if none is open.
	/// </summary>
	public partial PlaylistItemViewModel? CurrentPlaylist { get; private set; }

	/// <summary>
	/// Gets the number of the page that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage), nameof(HasMultiplePages))]
	public partial int PageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the stored playlists fill.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage), nameof(HasMultiplePages))]
	public partial int TotalPages { get; private set; }

	/// <summary>
	/// Gets the number of stored playlists, not only the ones on the page.
	/// </summary>
	public partial int TotalCount { get; private set; }

	/// <summary>
	/// Indicates whether a page before the shown one exists.
	/// </summary>
	public bool HasPreviousPage
		=> PageNumber > 1;

	/// <summary>
	/// Indicates whether a page after the shown one exists.
	/// </summary>
	public bool HasNextPage
		=> PageNumber < TotalPages;

	/// <summary>
	/// Indicates whether the playlists fill more than one page, the paging is hidden otherwise.
	/// </summary>
	public bool HasMultiplePages
		=> TotalPages > 1;

	/// <summary>
	/// Gets the status of the paging, e.g. "Page 1 of 3".
	/// </summary>
	public string PageStatus
		=> Resources.PageStatus.FormatMessage(PageNumber, TotalPages);

	/// <summary>
	/// Loads the list of stored playlists, the open playlist stays open.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadPlaylistsAsync(CancellationToken cancellationToken = default)
		=> await LoadPageAsync(PageNumber, cancellationToken).ConfigureAwait(true);

	/// <summary>
	/// Loads a page of the stored playlists, the open playlist stays open.
	/// </summary>
	/// <param name="pageNumber">The page to show, the first page is page one.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadPageAsync(int pageNumber, CancellationToken cancellationToken = default)
	{
		IPagedList<PlaylistSummaryResponse> summaries = await _playlistService
			.GetPlaylistsAsync(new PlaylistSearchQuery { PageNumber = pageNumber, PageSize = PageSize }, cancellationToken)
			.ConfigureAwait(true);

		int? currentId = CurrentPlaylist?.Id;
		Playlists.Clear();
		foreach (PlaylistSummaryResponse summary in summaries)
			Playlists.Add(new PlaylistItemViewModel(summary));

		PageNumber = summaries.MetaData.CurrentPage;
		TotalPages = summaries.MetaData.TotalPages;
		TotalCount = summaries.MetaData.TotalCount;
		RaisePropertyChanged(nameof(PageStatus));

		CurrentPlaylist = Playlists.FirstOrDefault(item => item.Id == currentId);
	}

	/// <summary>
	/// Opens a playlist in the editor, asking first what to do with unsaved changes of the open one.
	/// </summary>
	/// <param name="item">The playlist to open.</param>
	/// <returns><see langword="true"/> if the playlist is open; <see langword="false"/> if the user cancelled.</returns>
	public async Task<bool> OpenAsync(PlaylistItemViewModel item)
	{
		if (ReferenceEquals(item, CurrentPlaylist))
			return true;

		if (!await ConfirmCloseAsync().ConfigureAwait(true))
			return false;

		await OpenCoreAsync(item).ConfigureAwait(true);
		await OfferRemoteLogosAsync().ConfigureAwait(true);
		return true;
	}

	/// <summary>
	/// Asks what to do with unsaved changes before the open playlist is closed: save, discard or cancel.
	/// </summary>
	/// <returns><see langword="true"/> if the playlist may be closed; <see langword="false"/> if the user cancelled or saving failed.</returns>
	public async Task<bool> ConfirmCloseAsync()
	{
		if (!Editor.IsDirty || CurrentPlaylist is null)
			return true;

		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.SaveChangesQuestion.FormatMessage(Editor.Name))
			.ConfigureAwait(true);

		switch (result)
		{
			case NotificationResult.Yes:
				return await SaveAsync().ConfigureAwait(true);
			case NotificationResult.No:
				// Discard: show the stored version again, so editor and list match the database.
				await OpenCoreAsync(CurrentPlaylist).ConfigureAwait(true);
				return true;
			default:
				return false;
		}
	}

	[ActionCommand(CanExecute = nameof(IsEditorIdle), ExceptionHandler = nameof(OnError))]
	private async Task NewAsync()
	{
		_navigationService.NavigateTo<PlaylistsViewModel>();

		if (!await ConfirmCloseAsync().ConfigureAwait(true))
			return;

		string name = CreateUniqueName(Resources.NewPlaylistName);
		int id = await _playlistService
			.CreateAsync(name, new PlaylistModel())
			.ConfigureAwait(true);

		// Reloaded, so the page and its counters hold the new playlist; it is opened even when it
		// belongs to another page.
		await LoadPlaylistsAsync().ConfigureAwait(true);

		PlaylistItemViewModel item = Playlists.FirstOrDefault(playlist => playlist.Id == id) ?? new PlaylistItemViewModel(id, name, 0);
		await OpenCoreAsync(item).ConfigureAwait(true);
	}

	[ActionCommand(CanExecute = nameof(HasOpenPlaylist), ExceptionHandler = nameof(OnError))]
	private async Task DeleteAsync()
	{
		if (CurrentPlaylist is not { } item)
			return;

		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.DeletePlaylistQuestion.FormatMessage(item.Name))
			.ConfigureAwait(true);

		if (result is not NotificationResult.Yes)
			return;

		_ = await _playlistService.DeleteAsync(item.Id).ConfigureAwait(true);
		Editor.Clear();
		CurrentPlaylist = null;

		// The page may hold one playlist less than before, and one page less as well.
		if (PageNumber > 1 && Playlists.Count is 1)
			PageNumber--;

		await LoadPlaylistsAsync().ConfigureAwait(true);
	}

	[ActionCommand(CanExecute = nameof(IsEditorIdle), ExceptionHandler = nameof(OnError))]
	private async Task ImportAsync()
	{
		string? filePath = await _fileDialogService
			.ShowOpenFileDialogAsync(PlaylistFilter, Resources.ImportPlaylistTitle)
			.ConfigureAwait(true);

		if (filePath is null)
			return;

		_navigationService.NavigateTo<PlaylistsViewModel>();

		if (!await ConfirmCloseAsync().ConfigureAwait(true))
			return;

		int id = await _playlistService
			.ImportAsync(filePath)
			.ConfigureAwait(true);

		await LoadPlaylistsAsync().ConfigureAwait(true);

		if (Playlists.FirstOrDefault(item => item.Id == id) is { } imported)
		{
			await OpenCoreAsync(imported).ConfigureAwait(true);
			PublishStatus(Resources.PlaylistImported.FormatMessage(imported.Name));
			await OfferRemoteLogosAsync().ConfigureAwait(true);
		}
	}

	[ActionCommand(CanExecute = nameof(HasOpenPlaylist), ExceptionHandler = nameof(OnError))]
	private async Task StoreRemoteLogosAsync()
	{
		if (CurrentPlaylist is not null && await SaveAsync().ConfigureAwait(true))
			await StoreRemoteLogosCoreAsync().ConfigureAwait(true);
	}

	/// <summary>
	/// Offers to store the remote logos of the open playlist locally, unless the user declined it
	/// for this playlist before; a "No" is remembered.
	/// </summary>
	/// <remarks>
	/// The playlist is open already, so a failure is reported instead of thrown.
	/// </remarks>
	private async Task OfferRemoteLogosAsync()
	{
		if (CurrentPlaylist is not { } item)
			return;

		try
		{
			int count = await _playlistService
				.CountRemoteLogosToOfferAsync(item.Id)
				.ConfigureAwait(true);

			if (count is 0)
				return;

			NotificationResult result = await _notificationService
				.ShowQuestionAsync(Resources.StoreRemoteLogosQuestion.FormatMessage(count))
				.ConfigureAwait(true);

			if (result is NotificationResult.Yes)
				await StoreRemoteLogosCoreAsync().ConfigureAwait(true);
			else if (result is NotificationResult.No)
				await _playlistService.DeclineRemoteLogosAsync(item.Id).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	private async Task StoreRemoteLogosCoreAsync()
	{
		if (CurrentPlaylist is not { } item)
			return;

		(int stored, int total) = await Editor.StoreRemoteLogosAsync().ConfigureAwait(true);

		if (stored > 0)
			_eventService.Publish(new PlaylistSavedEvent(this, item.Id, item.Name, item.EntryCount));

		PublishStatus(Resources.RemoteLogosStored.FormatMessage(stored, total));
	}

	[ActionCommand(CanExecute = nameof(HasOpenPlaylist), ExceptionHandler = nameof(OnError))]
	private async Task ExportAsync()
	{
		if (CurrentPlaylist is not { } item || !await SaveAsync().ConfigureAwait(true))
			return;

		string? filePath = await _fileDialogService
			.ShowSaveFileDialogAsync(PlaylistFilter, Resources.ExportPlaylistTitle, $"{item.Name}.m3u")
			.ConfigureAwait(true);

		if (filePath is null)
			return;

		if (await _playlistService.ExportAsync(item.Id, filePath).ConfigureAwait(true))
			PublishStatus(Resources.PlaylistExported.FormatMessage(item.Name, filePath));
	}

	[ActionCommand(CanExecute = nameof(HasOpenPlaylist), ExceptionHandler = nameof(OnError))]
	private async Task MergeAsync()
	{
		string? filePath = await _fileDialogService
			.ShowOpenFileDialogAsync(PlaylistFilter, Resources.MergePlaylistTitle)
			.ConfigureAwait(true);

		if (filePath is not null)
			await Editor.MergeFileAsync(filePath).ConfigureAwait(true);
	}

	/// <summary>
	/// Saves the open playlist if it has changes; an invalid playlist is not saved and the reason is shown.
	/// </summary>
	private async Task<bool> SaveAsync()
	{
		if (!Editor.IsDirty || CurrentPlaylist is not { } item)
			return true;

		if (Editor.ValidationMessage is { } reason)
		{
			await _notificationService
				.ShowWarningAsync(Resources.PlaylistCannotBeSaved.FormatMessage(reason))
				.ConfigureAwait(true);
			return false;
		}

		if (_savedElsewhere)
		{
			NotificationResult result = await _notificationService
				.ShowQuestionAsync(Resources.PlaylistOverwriteQuestion.FormatMessage(item.Name))
				.ConfigureAwait(true);

			if (result is not NotificationResult.Yes)
				return false;
		}

		if (!await Editor.SaveAsync().ConfigureAwait(true))
			return false;

		_savedElsewhere = false;
		item.Update(Editor.Name.Trim(), Editor.Entries.Count);
		_eventService.Publish(new PlaylistSavedEvent(this, item.Id, item.Name, item.EntryCount));
		PublishStatus(Resources.PlaylistSaved.FormatMessage(item.Name));
		return true;
	}

	private async Task OpenCoreAsync(PlaylistItemViewModel item)
	{
		if (await Editor.LoadAsync(item.Id, item.Name).ConfigureAwait(true))
		{
			CurrentPlaylist = item;
			_savedElsewhere = false;
			return;
		}

		// Deleted elsewhere in the meantime.
		Playlists.Remove(item);
		CurrentPlaylist = null;
	}

	private void OnPlaylistSaved(PlaylistSavedEvent e)
	{
		if (!ReferenceEquals(e.Source, this))
			Invoke(() => _ = ApplySavedElsewhereAsync(e));
	}

	/// <summary>
	/// Shows the version another screen saved, unless there are unsaved changes: they are kept, and
	/// the next save asks before it overwrites the stored version.
	/// </summary>
	private async Task ApplySavedElsewhereAsync(PlaylistSavedEvent e)
	{
		Playlists.FirstOrDefault(playlist => playlist.Id == e.PlaylistId)?.Update(e.Name, e.EntryCount);

		if (CurrentPlaylist is not { } item || item.Id != e.PlaylistId)
			return;

		_savedElsewhere = true;

		if (Editor.IsDirty)
			return;

		try
		{
			await OpenCoreAsync(item).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	[ActionCommand(CanExecute = nameof(CanPreviousPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousPageAsync()
		=> LoadPageAsync(PageNumber - 1);

	[ActionCommand(CanExecute = nameof(CanNextPage), ExceptionHandler = nameof(OnError))]
	private Task NextPageAsync()
		=> LoadPageAsync(PageNumber + 1);

	[ActionCommand(Name = nameof(SaveCommand), CanExecute = nameof(CanSave), ExceptionHandler = nameof(OnError))]
	private async Task RunSaveAsync()
		=> await SaveAsync().ConfigureAwait(true);

	private bool CanPreviousPage
		=> HasPreviousPage && !Editor.IsBusy;

	private bool CanNextPage
		=> HasNextPage && !Editor.IsBusy;

	private bool CanSave
		=> Editor.CanSave;

	private bool IsEditorIdle
		=> !Editor.IsBusy;

	partial void OnCurrentPlaylistChanged(PlaylistItemViewModel? value)
		=> RaiseCommandStatesChanged();

	private string CreateUniqueName(string baseName)
	{
		HashSet<string> names = new(Playlists.Select(item => item.Name), StringComparer.CurrentCultureIgnoreCase);
		string name = baseName;

		for (int number = 2; names.Contains(name); number++)
			name = $"{baseName} ({number})";

		return name;
	}

	private bool HasOpenPlaylist()
		=> CurrentPlaylist is not null && !Editor.IsBusy;

	/// <summary>
	/// Makes every command report its state again.
	/// </summary>
	/// <remarks>
	/// A menu item takes the state of its command only when the command says it changed, not when
	/// it is assigned, so the view asks for it once after it is shown.
	/// </remarks>
	public void RefreshCommandStates()
		=> RaiseCommandStatesChanged();

	private void RaiseCommandStatesChanged()
	{
		_previousPageCommand?.RaiseCanExecuteChanged();
		_nextPageCommand?.RaiseCanExecuteChanged();
		_newCommand?.RaiseCanExecuteChanged();
		_deleteCommand?.RaiseCanExecuteChanged();
		_importCommand?.RaiseCanExecuteChanged();
		_exportCommand?.RaiseCanExecuteChanged();
		_saveCommand?.RaiseCanExecuteChanged();
		_mergeCommand?.RaiseCanExecuteChanged();
		_storeRemoteLogosCommand?.RaiseCanExecuteChanged();
	}

	private void PublishStatus(string message)
		=> _eventService.Publish(new DelayedStatusChangedEvent(message));

	private void OnError(Exception exception)
		=> _eventService.Publish(new ErrorOccuredEvent(Resources.PlaylistOperationFailed, exception));
}
