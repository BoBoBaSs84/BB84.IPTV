// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Collections.ObjectModel;

using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Application.Contracts.Queries;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Extensions;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the guide overview screen: which providers carry a guide for a channel, searched
/// across every provider and ordered by any of its columns.
/// </summary>
/// <remarks>
/// The screen only reads. The mapping of a playlist stays with <see cref="GuideViewModel"/>.
/// </remarks>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class GuideOverviewViewModel : ViewModelBase, INavigateable, IDisposable
{
	/// <summary>
	/// The number of guides that are shown at once.
	/// </summary>
	private const int GuidePageSize = PagedQuery.MinPageSize;

	private readonly IGuideService _guideService;
	private readonly IEventService _eventService;
	private readonly List<GuideSiteResponse> _allProviders = [];
	private CancellationTokenSource? _loadTokenSource;
	private bool _providersLoaded;
	private bool _filteringProviders;
	private GuideSiteResponse? _selectedProvider;

	/// <summary>
	/// Initializes a new instance of the <see cref="GuideOverviewViewModel"/> class.
	/// </summary>
	/// <param name="guideService">The service that searches the guides and the providers.</param>
	/// <param name="eventService">The service that publishes status and error events.</param>
	public GuideOverviewViewModel(IGuideService guideService, IEventService eventService)
	{
		_guideService = guideService;
		_eventService = eventService;
		_searchText = string.Empty;
		_pageNumber = 1;
		_statusMessage = string.Empty;
		_providerStatusMessage = string.Empty;
		_providerSearchText = string.Empty;

		// The commands depend on the selection and the rows, the UI only re-queries them when told so.
		PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		Guides.CollectionChanged += (s, e) => RaiseCommandStatesChanged();
	}

	/// <summary>
	/// Gets the providers the program guides are grabbed from, the ones the filter keeps.
	/// </summary>
	public ObservableCollection<GuideSiteResponse> Providers { get; } = [];

	/// <summary>
	/// Gets the guides of the current page, one per channel and provider.
	/// </summary>
	public ObservableCollection<GuideOptionResponse> Guides { get; } = [];

	/// <summary>
	/// Gets or sets the text the providers are filtered by, which is done without the database.
	/// </summary>
	public partial string ProviderSearchText { get; set; }

	partial void OnProviderSearchTextChanged(string value)
		=> FilterProviders();

	/// <summary>
	/// Gets or sets the provider the guides are limited to, <see langword="null"/> for every provider.
	/// </summary>
	public GuideSiteResponse? SelectedProvider
	{
		get => _selectedProvider;
		set
		{
			// The filter rebuilds the list, which makes a bound list drop its selection on its own.
			if (_filteringProviders || Equals(_selectedProvider, value))
				return;

			RaisePropertyChanging(nameof(SelectedProvider));
			_selectedProvider = value;
			RaisePropertyChanged(nameof(SelectedProvider));
			_ = LoadAndReportAsync(1);
		}
	}

	/// <summary>
	/// Gets or sets the text a guide must hold, in its channel, provider, identifiers or language.
	/// </summary>
	public partial string SearchText { get; set; }

	/// <summary>
	/// Gets the number of the page that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int PageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the guides of the search have.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousPage), nameof(HasNextPage))]
	public partial int TotalPages { get; private set; }

	/// <summary>
	/// Gets the number of guides the search found.
	/// </summary>
	public partial int TotalCount { get; private set; }

	/// <summary>
	/// Indicates whether a page of guides comes before the one that is shown.
	/// </summary>
	public bool HasPreviousPage
		=> PageNumber > 1;

	/// <summary>
	/// Indicates whether a page of guides comes after the one that is shown.
	/// </summary>
	public bool HasNextPage
		=> PageNumber < TotalPages;

	/// <summary>
	/// Indicates whether the view model is busy performing a long-running operation.
	/// </summary>
	public partial bool IsBusy { get; private set; }

	/// <summary>
	/// Gets what the result shows, e.g. which page of how many guides.
	/// </summary>
	public partial string StatusMessage { get; private set; }

	/// <summary>
	/// Gets what the provider list shows, e.g. how many providers the filter keeps.
	/// </summary>
	public partial string ProviderStatusMessage { get; private set; }

	[ActionCommand(CanExecute = nameof(CanSearch), ExceptionHandler = nameof(OnError))]
	private Task SearchAsync()
		=> LoadAsync(1);

	private bool CanSearch
		=> !IsBusy;

	[ActionCommand(CanExecute = nameof(CanPreviousPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousPageAsync()
		=> LoadAsync(PageNumber - 1);

	private bool CanPreviousPage
		=> !IsBusy && HasPreviousPage;

	[ActionCommand(CanExecute = nameof(CanNextPage), ExceptionHandler = nameof(OnError))]
	private Task NextPageAsync()
		=> LoadAsync(PageNumber + 1);

	private bool CanNextPage
		=> !IsBusy && HasNextPage;

	[ActionCommand(CanExecute = nameof(CanRefreshProviders), ExceptionHandler = nameof(OnError))]
	private Task RefreshProvidersAsync()
		=> LoadProvidersAsync(true);

	private bool CanRefreshProviders
		=> !IsBusy;

	[ActionCommand(CanExecute = nameof(CanClearProvider))]
	private void ClearProvider()
		=> SelectedProvider = null;

	private bool CanClearProvider
		=> !IsBusy && SelectedProvider is not null;

	/// <summary>
	/// Loads the providers and the first page of guides, and reports a failure instead of throwing.
	/// </summary>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAndReportAsync()
	{
		try
		{
			await LoadProvidersAsync().ConfigureAwait(true);
			await LoadAsync(1).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Loads the providers the program guides are grabbed from, once per screen unless a fresh read
	/// is asked for.
	/// </summary>
	/// <param name="force">Reads the providers again although they were read before.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadProvidersAsync(bool force = false, CancellationToken cancellationToken = default)
	{
		if (_providersLoaded && !force)
			return;

		IsBusy = true;

		try
		{
			IReadOnlyList<GuideSiteResponse> providers = await _guideService
				.GetSitesAsync(cancellationToken)
				.ConfigureAwait(true);

			_allProviders.Clear();
			_allProviders.AddRange(providers);
			_providersLoaded = true;

			FilterProviders();
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Loads one page of the guides the search finds.
	/// </summary>
	/// <remarks>
	/// A search that is still running is cancelled, so the result of the newest one is shown.
	/// </remarks>
	/// <param name="pageNumber">The page to show, the first page is page one.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAsync(int pageNumber)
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
			IPagedList<GuideOptionResponse> guides = await _guideService
				.SearchGuidesAsync(
					new GuideSearchQuery
					{
						SearchText = SearchText,
						Site = SelectedProvider?.Site,
						PageNumber = pageNumber,
						PageSize = GuidePageSize
					},
					tokenSource.Token)
				.ConfigureAwait(true);

			Guides.Clear();
			foreach (GuideOptionResponse guide in guides)
				Guides.Add(guide);

			PageNumber = guides.MetaData.CurrentPage;
			TotalPages = guides.MetaData.TotalPages;
			TotalCount = guides.MetaData.TotalCount;
			StatusMessage = TotalCount is 0
				? Resources.GuideOverviewNoResult
				: Resources.GuideSitePageStatus.FormatMessage(PageNumber, TotalPages, TotalCount);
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
	/// Releases what a search that is still running needs.
	/// </summary>
	public void Dispose()
	{
		CancellationTokenSource? tokenSource = Interlocked.Exchange(ref _loadTokenSource, null);

		tokenSource?.Dispose();
	}

	/// <summary>
	/// Loads like <see cref="LoadAsync(int)"/> and reports a failure instead of throwing.
	/// </summary>
	private async Task LoadAndReportAsync(int pageNumber)
	{
		try
		{
			await LoadAsync(pageNumber).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Keeps the providers whose name holds the filter.
	/// </summary>
	private void FilterProviders()
	{
		// A rebuild makes a bound list drop its selection, which must not start a search of its own.
		_filteringProviders = true;

		try
		{
			string text = ProviderSearchText.Trim();

			Providers.Clear();
			foreach (GuideSiteResponse provider in _allProviders)
			{
				if (text.Length is 0 || provider.Site.Contains(text, StringComparison.OrdinalIgnoreCase))
					Providers.Add(provider);
			}

			ProviderStatusMessage = Resources.GuideOverviewProvidersStatus.FormatMessage(Providers.Count, _allProviders.Count);
		}
		finally
		{
			_filteringProviders = false;
		}
	}

	private void RaiseCommandStatesChanged()
	{
		_searchCommand?.RaiseCanExecuteChanged();
		_previousPageCommand?.RaiseCanExecuteChanged();
		_nextPageCommand?.RaiseCanExecuteChanged();
		_refreshProvidersCommand?.RaiseCanExecuteChanged();
		_clearProviderCommand?.RaiseCanExecuteChanged();
	}

	private void OnError(Exception exception)
		=> _eventService.Publish(new ErrorOccuredEvent(Resources.GuideOperationFailed, exception));
}
