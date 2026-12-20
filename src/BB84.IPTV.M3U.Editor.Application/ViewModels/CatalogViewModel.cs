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
using BB84.IPTV.M3U.Editor.Application.Common;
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
/// Represents the channel screen: the searchable iptv-org catalog and the user defined channels.
/// </summary>
/// <remarks>
/// Channels are added to the playlist that is open in the editor, the editor itself stays on the
/// playlist screen, so the added entries are saved with the playlist as usual.
/// </remarks>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class CatalogViewModel : ViewModelBase, INavigateable
{
	/// <summary>
	/// The number of channels per page, a compromise between the number of pages and the time one page takes.
	/// </summary>
	public const int PageSize = 500;

	/// <summary>
	/// The number of user defined channels per page.
	/// </summary>
	public const int CustomChannelPageSize = PagedQuery.MaxPageSize;

	private readonly ICatalogService _catalogService;
	private readonly ICustomChannelService _customChannelService;
	private readonly INotificationService _notificationService;
	private readonly IEventService _eventService;
	private bool _filtersLoaded;

	/// <summary>
	/// Initializes a new instance of the <see cref="CatalogViewModel"/> class.
	/// </summary>
	/// <param name="catalogService">The service that searches the imported catalog.</param>
	/// <param name="customChannelService">The service that stores the user defined channels.</param>
	/// <param name="notificationService">The service that shows messages and questions.</param>
	/// <param name="eventService">The service that publishes status and error events.</param>
	/// <param name="editor">The editor of the open playlist, the channels are added to it.</param>
	public CatalogViewModel(ICatalogService catalogService, ICustomChannelService customChannelService, INotificationService notificationService, IEventService eventService, PlaylistViewModel editor)
	{
		_catalogService = catalogService;
		_customChannelService = customChannelService;
		_notificationService = notificationService;
		_eventService = eventService;
		Editor = editor;
		_searchText = string.Empty;
		_resultMessage = string.Empty;
		_pageNumber = 1;
		_customChannelPageNumber = 1;

		// The commands depend on the editor, the selection and the result, the UI only re-queries them when told so.
		Editor.PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		Channels.CollectionChanged += (s, e) => RaiseCommandStatesChanged();
	}

	/// <summary>
	/// Gets the editor of the open playlist.
	/// </summary>
	public PlaylistViewModel Editor { get; }

	/// <summary>
	/// Gets the countries a search can be filtered by.
	/// </summary>
	public ObservableCollection<CatalogFilterValue> Countries { get; } = [];

	/// <summary>
	/// Gets the languages a search can be filtered by.
	/// </summary>
	public ObservableCollection<CatalogFilterValue> Languages { get; } = [];

	/// <summary>
	/// Gets the categories a search can be filtered by.
	/// </summary>
	public ObservableCollection<CatalogFilterValue> Categories { get; } = [];

	/// <summary>
	/// Gets the channels found by the last search.
	/// </summary>
	public ObservableCollection<CatalogChannelViewModel> Channels { get; } = [];

	/// <summary>
	/// Gets the stored user defined channels.
	/// </summary>
	public ObservableCollection<CustomChannelViewModel> CustomChannels { get; } = [];

	/// <summary>
	/// Gets or sets the text the channel name or the iptv-org identifier must contain.
	/// </summary>
	public partial string SearchText { get; set; }

	/// <summary>
	/// Gets or sets the country the channels must be based in, <see langword="null"/> for all countries.
	/// </summary>
	public partial CatalogFilterValue? SelectedCountry { get; set; }

	/// <summary>
	/// Gets or sets the language the channels must broadcast in, <see langword="null"/> for all languages.
	/// </summary>
	public partial CatalogFilterValue? SelectedLanguage { get; set; }

	/// <summary>
	/// Gets or sets the category the channels must belong to, <see langword="null"/> for all categories.
	/// </summary>
	public partial CatalogFilterValue? SelectedCategory { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether channels marked as NSFW are part of the result.
	/// </summary>
	public partial bool IncludeNsfw { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether channels without a stream are part of the result.
	/// </summary>
	public partial bool IncludeWithoutStream { get; set; }

	/// <summary>
	/// Gets the result of the last search, e.g. the page and the number of channels found.
	/// </summary>
	public partial string ResultMessage { get; private set; }

	/// <summary>
	/// Gets the number of the page that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int PageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the result has.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int TotalPages { get; private set; }

	/// <summary>
	/// Gets the number of channels the search found, not only the ones on the page.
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
	/// Indicates whether the view model is busy performing a long-running operation.
	/// </summary>
	public partial bool IsBusy { get; private set; }

	/// <summary>
	/// Gets or sets the selected catalog channel.
	/// </summary>
	public partial CatalogChannelViewModel? SelectedChannel { get; set; }

	/// <summary>
	/// Indicates whether a custom channel is selected, so the detail panel is shown.
	/// </summary>
	public bool SelectedCustomChannelVisible
		=> SelectedCustomChannel is not null;

	/// <summary>
	/// Gets or sets the selected user defined channel.
	/// </summary>
	[AlsoNotify(nameof(SelectedCustomChannelVisible))]
	public partial CustomChannelViewModel? SelectedCustomChannel { get; set; }

	partial void OnSelectedCustomChannelChanged(CustomChannelViewModel? oldValue, CustomChannelViewModel? newValue)
	{
		oldValue?.PropertyChanged -= OnCustomChannelPropertyChanged;
		newValue?.PropertyChanged += OnCustomChannelPropertyChanged;
	}

	private bool CanSearch
		=> !IsBusy;

	[ActionCommand(CanExecute = nameof(CanPreviousPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousPageAsync()
		=> LoadPageAsync(PageNumber - 1);

	private bool CanPreviousPage
		=> !IsBusy && HasPreviousPage;

	[ActionCommand(CanExecute = nameof(CanNextPage), ExceptionHandler = nameof(OnError))]
	private Task NextPageAsync()
		=> LoadPageAsync(PageNumber + 1);

	private bool CanNextPage
		=> !IsBusy && HasNextPage;

	private bool CanResetFilters
		=> !IsBusy;

	private bool CanAddChannel
		=> CanAddToPlaylist && SelectedChannel is not null;

	private bool CanAddAllChannels
		=> CanAddToPlaylist && Channels.Count > 0;

	private bool CanNewCustomChannel
		=> !IsBusy;

	private bool CanSaveCustomChannel
		=> !IsBusy && SelectedCustomChannel?.IsValid is true;

	private bool CanDeleteCustomChannel
		=> !IsBusy && SelectedCustomChannel is not null;

	private bool CanAddCustomChannel
		=> CanAddToPlaylist && SelectedCustomChannel?.IsValid is true;

	/// <summary>
	/// Gets the number of the custom channel page that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousCustomChannelPage), nameof(HasNextCustomChannelPage), nameof(HasMultipleCustomChannelPages), nameof(CustomChannelPageStatus))]
	public partial int CustomChannelPageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the stored custom channels fill.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousCustomChannelPage), nameof(HasNextCustomChannelPage), nameof(HasMultipleCustomChannelPages), nameof(CustomChannelPageStatus))]
	public partial int CustomChannelTotalPages { get; private set; }

	/// <summary>
	/// Indicates whether a custom channel page before the shown one exists.
	/// </summary>
	public bool HasPreviousCustomChannelPage
		=> CustomChannelPageNumber > 1;

	/// <summary>
	/// Indicates whether a custom channel page after the shown one exists.
	/// </summary>
	public bool HasNextCustomChannelPage
		=> CustomChannelPageNumber < CustomChannelTotalPages;

	/// <summary>
	/// Indicates whether the custom channels fill more than one page, the paging is hidden otherwise.
	/// </summary>
	public bool HasMultipleCustomChannelPages
		=> CustomChannelTotalPages > 1;

	/// <summary>
	/// Gets the status of the custom channel paging, e.g. "Page 1 of 3".
	/// </summary>
	public string CustomChannelPageStatus
		=> Resources.PageStatus.FormatMessage(CustomChannelPageNumber, CustomChannelTotalPages);

	[ActionCommand(CanExecute = nameof(CanPreviousCustomChannelPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousCustomChannelPageAsync()
		=> LoadCustomChannelPageAsync(CustomChannelPageNumber - 1);

	private bool CanPreviousCustomChannelPage
		=> !IsBusy && HasPreviousCustomChannelPage;

	[ActionCommand(CanExecute = nameof(CanNextCustomChannelPage), ExceptionHandler = nameof(OnError))]
	private Task NextCustomChannelPageAsync()
		=> LoadCustomChannelPageAsync(CustomChannelPageNumber + 1);

	private bool CanNextCustomChannelPage
		=> !IsBusy && HasNextCustomChannelPage;

	/// <summary>
	/// Loads like <see cref="LoadAsync"/> and reports a failure instead of throwing.
	/// </summary>
	/// <remarks>
	/// For callers that cannot await, e.g. a view that is shown; a failure would be lost otherwise,
	/// leaving an empty screen without a reason.
	/// </remarks>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAndReportAsync()
	{
		try
		{
			await LoadAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Loads the filter values and the stored custom channels, the filter values only once.
	/// </summary>
	/// <remarks>
	/// Runs whenever the screen is shown, so unsaved custom channels are kept instead of loaded over.
	/// </remarks>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
	{
		IsBusy = true;

		try
		{
			if (!_filtersLoaded)
			{
				CatalogFilterResponse filters = await _catalogService
					.GetFiltersAsync(cancellationToken)
					.ConfigureAwait(true);

				Fill(Countries, filters.Countries);
				Fill(Languages, filters.Languages);
				Fill(Categories, filters.Categories);

				// An empty catalog is imported later, so the values are loaded again on the next visit.
				_filtersLoaded = Countries.Count > 0 || Languages.Count > 0 || Categories.Count > 0;
			}

			if (!CustomChannels.Any(channel => channel.IsDirty))
				await LoadCustomChannelsAsync(cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Searches with the current filter, starting again at the first page.
	/// </summary>
	[ActionCommand(CanExecute = nameof(CanSearch), ExceptionHandler = nameof(OnError))]
	private async Task SearchAsync()
		=> await LoadPageAsync(1).ConfigureAwait(true);

	private async Task LoadPageAsync(int pageNumber)
	{
		IsBusy = true;

		try
		{
			CatalogSearchQuery query = new()
			{
				SearchText = SearchText,
				Country = SelectedCountry?.Code,
				Language = SelectedLanguage?.Code,
				Category = SelectedCategory?.Code,
				IncludeNsfw = IncludeNsfw,
				IncludeWithoutStream = IncludeWithoutStream,
				PageNumber = pageNumber,
				PageSize = PageSize
			};

			IPagedList<CatalogChannelResponse> channels = await _catalogService
				.SearchAsync(query)
				.ConfigureAwait(true);

			Channels.Clear();
			foreach (CatalogChannelResponse channel in channels)
				Channels.Add(new CatalogChannelViewModel(channel));

			SelectedChannel = Channels.FirstOrDefault();
			PageNumber = channels.MetaData.CurrentPage;
			TotalPages = channels.MetaData.TotalPages;
			TotalCount = channels.MetaData.TotalCount;
			ResultMessage = TotalCount > 0
				? Resources.CatalogPageStatus.FormatMessage(PageNumber, TotalPages, TotalCount)
				: Resources.CatalogChannelsFound.FormatMessage(0);
		}
		finally
		{
			IsBusy = false;
		}
	}

	[ActionCommand(CanExecute = nameof(CanResetFilters))]
	private void ResetFilters()
	{
		SearchText = string.Empty;
		SelectedCountry = null;
		SelectedLanguage = null;
		SelectedCategory = null;
		IncludeNsfw = false;
		IncludeWithoutStream = false;
		Channels.Clear();
		SelectedChannel = null;
		ResultMessage = string.Empty;
		PageNumber = 1;
		TotalPages = 0;
		TotalCount = 0;
	}

	[ActionCommand(Name = "AddChannelCommand", CanExecute = nameof(CanAddChannel))]
	private void AddSelectedChannel()
	{
		if (SelectedChannel is { } channel)
			AddEntries([channel.Channel.ToEntry()]);
	}

	[ActionCommand(CanExecute = nameof(CanAddAllChannels))]
	private void AddAllChannels()
		=> AddEntries([.. Channels.Select(channel => channel.Channel.ToEntry())]);

	[ActionCommand(Name = "AddCustomChannelCommand", CanExecute = nameof(CanAddCustomChannel))]
	private void AddSelectedCustomChannel()
	{
		if (SelectedCustomChannel is { IsValid: true } channel)
			AddEntries([channel.ToResponse().ToEntry()]);
	}

	private void AddEntries(IReadOnlyList<EntryModel> entries)
	{
		if (!CanAddToPlaylist)
		{
			ResultMessage = Resources.CatalogNoPlaylistOpen;
			return;
		}

		int added = Editor.AddEntries(entries);
		if (added > 0)
			PublishStatus(Resources.CatalogChannelsAdded.FormatMessage(added, Editor.Name));
	}

	[ActionCommand(CanExecute = nameof(CanNewCustomChannel))]
	private void NewCustomChannel()
	{
		CustomChannelViewModel channel = new(Resources.NewCustomChannelName);
		CustomChannels.Add(channel);
		SelectedCustomChannel = channel;
	}

	[ActionCommand(CanExecute = nameof(CanSaveCustomChannel), ExceptionHandler = nameof(OnError))]
	private async Task SaveCustomChannelAsync()
	{
		if (SelectedCustomChannel is not { IsValid: true } channel)
			return;

		IsBusy = true;

		try
		{
			if (channel.IsNew)
			{
				int id = await _customChannelService
					.CreateAsync(channel.ToResponse())
					.ConfigureAwait(true);

				channel.MarkStored(id);

				// Reloaded, so the stored order and the page counters hold the new channel.
				await LoadCustomChannelPageAsync(CustomChannelPageNumber).ConfigureAwait(true);
			}
			else if (!await _customChannelService.UpdateAsync(channel.ToResponse()).ConfigureAwait(true))
			{
				// Deleted elsewhere in the meantime.
				CustomChannels.Remove(channel);
				SelectedCustomChannel = null;
				return;
			}
			else
			{
				channel.MarkStored(channel.Id);
			}

			PublishStatus(Resources.CustomChannelSaved.FormatMessage(channel.Name));
		}
		finally
		{
			IsBusy = false;
		}
	}

	[ActionCommand(CanExecute = nameof(CanDeleteCustomChannel), ExceptionHandler = nameof(OnError))]
	private async Task DeleteCustomChannelAsync()
	{
		if (SelectedCustomChannel is not { } channel)
			return;

		if (!channel.IsNew)
		{
			NotificationResult result = await _notificationService
				.ShowQuestionAsync(Resources.DeleteCustomChannelQuestion.FormatMessage(channel.Name))
				.ConfigureAwait(true);

			if (result is not NotificationResult.Yes)
				return;

			IsBusy = true;

			try
			{
				_ = await _customChannelService
					.DeleteAsync(channel.Id)
					.ConfigureAwait(true);
			}
			finally
			{
				IsBusy = false;
			}
		}

		_ = CustomChannels.Remove(channel);
		SelectedCustomChannel = CustomChannels.FirstOrDefault();

		if (channel.IsNew)
			return;

		// The page may hold one channel less than before, and one page less as well.
		if (CustomChannelPageNumber > 1 && CustomChannels.Count is 0)
			CustomChannelPageNumber--;

		await LoadCustomChannelPageAsync(CustomChannelPageNumber).ConfigureAwait(true);
	}

	private async Task LoadCustomChannelsAsync(CancellationToken cancellationToken)
		=> await LoadCustomChannelPageAsync(CustomChannelPageNumber, cancellationToken).ConfigureAwait(true);

	private async Task LoadCustomChannelPageAsync(int pageNumber, CancellationToken cancellationToken = default)
	{
		IPagedList<CustomChannelResponse> channels = await _customChannelService
			.GetChannelsAsync(new CustomChannelSearchQuery { PageNumber = pageNumber, PageSize = CustomChannelPageSize }, cancellationToken)
			.ConfigureAwait(true);

		int? selectedId = SelectedCustomChannel?.Id;
		CustomChannels.Clear();
		foreach (CustomChannelResponse channel in channels)
			CustomChannels.Add(new CustomChannelViewModel(channel));

		CustomChannelPageNumber = channels.MetaData.CurrentPage;
		CustomChannelTotalPages = channels.MetaData.TotalPages;

		// The channel that was selected before stays selected, otherwise the first one is shown.
		SelectedCustomChannel = CustomChannels.FirstOrDefault(channel => channel.Id == selectedId)
			?? CustomChannels.FirstOrDefault();
	}

	private bool CanAddToPlaylist
		=> Editor.HasPlaylist && !Editor.IsBusy && !IsBusy;

	private static void Fill(ObservableCollection<CatalogFilterValue> target, IReadOnlyList<CatalogFilterValue> values)
	{
		target.Clear();
		foreach (CatalogFilterValue value in values)
			target.Add(value);
	}

	private void OnCustomChannelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		=> RaiseCommandStatesChanged();

	private void RaiseCommandStatesChanged()
	{
		_searchCommand?.RaiseCanExecuteChanged();
		_previousPageCommand?.RaiseCanExecuteChanged();
		_nextPageCommand?.RaiseCanExecuteChanged();
		_resetFiltersCommand?.RaiseCanExecuteChanged();
		_addChannelCommand?.RaiseCanExecuteChanged();
		_addAllChannelsCommand?.RaiseCanExecuteChanged();
		_newCustomChannelCommand?.RaiseCanExecuteChanged();
		_saveCustomChannelCommand?.RaiseCanExecuteChanged();
		_deleteCustomChannelCommand?.RaiseCanExecuteChanged();
		_addCustomChannelCommand?.RaiseCanExecuteChanged();
		_previousCustomChannelPageCommand?.RaiseCanExecuteChanged();
		_nextCustomChannelPageCommand?.RaiseCanExecuteChanged();
	}

	private void PublishStatus(string message)
		=> _eventService.Publish(new DelayedStatusChangedEvent(message));

	private void OnError(Exception exception)
		=> _eventService.Publish(new ErrorOccuredEvent(Resources.CatalogOperationFailed, exception));
}
