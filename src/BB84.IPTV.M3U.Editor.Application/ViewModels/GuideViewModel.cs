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
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Extensions;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.IPTV.M3U.Editor.Domain.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the guide screen: which playlist is mapped to which guide sites, and the export of
/// the <c>channels.xml</c> the iptv-org EPG grabber reads.
/// </summary>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class GuideViewModel : ViewModelBase, INavigateable
{
	/// <summary>
	/// The file type filter of the <c>channels.xml</c>.
	/// </summary>
	public const string ChannelsFilter = "XML Files (*.xml)|*.xml|All Files (*.*)|*.*";

	/// <summary>
	/// The name the export is suggested with, as the EPG grabber expects it.
	/// </summary>
	public const string ChannelsFileName = "channels.xml";

	/// <summary>
	/// The number of guides of a site that are shown at once.
	/// </summary>
	private const int SiteChannelPageSize = PagedQuery.MinPageSize;

	private readonly IGuideService _guideService;
	private readonly IPlaylistService _playlistService;
	private readonly IFileDialogService _fileDialogService;
	private readonly IEventService _eventService;
	private bool _sitesLoaded;

	/// <summary>
	/// Initializes a new instance of the <see cref="GuideViewModel"/> class.
	/// </summary>
	/// <param name="guideService">The service that maps the entries and writes the file.</param>
	/// <param name="playlistService">The service that stores the playlists.</param>
	/// <param name="fileDialogService">The service that shows file dialogs.</param>
	/// <param name="eventService">The service that publishes status and error events.</param>
	public GuideViewModel(IGuideService guideService, IPlaylistService playlistService, IFileDialogService fileDialogService, IEventService eventService)
	{
		_guideService = guideService;
		_playlistService = playlistService;
		_fileDialogService = fileDialogService;
		_eventService = eventService;
		_siteSearchText = string.Empty;
		_optionsStatusMessage = string.Empty;
		_siteStatusMessage = string.Empty;
		_siteChannelPageNumber = 1;
		_statusMessage = string.Empty;

		// The commands depend on the selection and the rows, the UI only re-queries them when told so.
		PropertyChanged += (s, e) => RaiseCommandStatesChanged();
		Mappings.CollectionChanged += (s, e) => RaiseCommandStatesChanged();
	}

	/// <summary>
	/// Gets the stored playlists to pick from.
	/// </summary>
	public ObservableCollection<PlaylistItemViewModel> Playlists { get; } = [];

	/// <summary>
	/// Gets the entries of the selected playlist and what they become in the <c>channels.xml</c>.
	/// </summary>
	public ObservableCollection<GuideMappingViewModel> Mappings { get; } = [];

	/// <summary>
	/// Gets the guides the catalog knows for the selected entry, the one of its feed first.
	/// </summary>
	public ObservableCollection<GuideOptionResponse> Options { get; } = [];

	/// <summary>
	/// Gets the sites the program guides are grabbed from.
	/// </summary>
	public ObservableCollection<GuideSiteResponse> Sites { get; } = [];

	/// <summary>
	/// Gets the guides of the selected site, one page of them.
	/// </summary>
	public ObservableCollection<GuideOptionResponse> SiteChannels { get; } = [];

	/// <summary>
	/// Gets or sets the row the guides are shown and applied for.
	/// </summary>
	public partial GuideMappingViewModel? SelectedMapping { get; set; }

	partial void OnSelectedMappingChanged(GuideMappingViewModel? value)
		=> _ = LoadOptionsAndReportAsync();

	/// <summary>
	/// Gets or sets the guide that is applied to the selected row.
	/// </summary>
	public partial GuideOptionResponse? SelectedOption { get; set; }

	/// <summary>
	/// Gets or sets the site whose guides are looked through.
	/// </summary>
	public partial GuideSiteResponse? SelectedSite { get; set; }

	partial void OnSelectedSiteChanged(GuideSiteResponse? value)
		=> _ = LoadSiteChannelsAndReportAsync(1);

	/// <summary>
	/// Gets or sets the guide of the site that is applied to the selected row.
	/// </summary>
	public partial GuideOptionResponse? SelectedSiteChannel { get; set; }

	/// <summary>
	/// Gets or sets the text the guides of the selected site are searched with.
	/// </summary>
	public partial string SiteSearchText { get; set; }

	/// <summary>
	/// Gets what is known about the guides of the selected row.
	/// </summary>
	public partial string OptionsStatusMessage { get; private set; }

	/// <summary>
	/// Gets what the site browser shows, e.g. how many sites are known.
	/// </summary>
	public partial string SiteStatusMessage { get; private set; }

	/// <summary>
	/// Gets the number of the page of guides that is shown, the first page is page one.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousSiteChannelPage), nameof(HasNextSiteChannelPage))]
	public partial int SiteChannelPageNumber { get; private set; }

	/// <summary>
	/// Gets the number of pages the guides of the selected site have.
	/// </summary>
	[AlsoNotify(nameof(HasPreviousSiteChannelPage), nameof(HasNextSiteChannelPage))]
	public partial int SiteChannelTotalPages { get; private set; }

	/// <summary>
	/// Indicates whether a page of guides comes before the one that is shown.
	/// </summary>
	public bool HasPreviousSiteChannelPage
		=> SiteChannelPageNumber > 1;

	/// <summary>
	/// Indicates whether a page of guides comes after the one that is shown.
	/// </summary>
	public bool HasNextSiteChannelPage
		=> SiteChannelPageNumber < SiteChannelTotalPages;

	/// <summary>
	/// Gets or sets the playlist whose entries are mapped.
	/// </summary>
	public partial PlaylistItemViewModel? SelectedPlaylist { get; set; }

	partial void OnSelectedPlaylistChanged(PlaylistItemViewModel? value)
		=> _ = LoadMappingsAndReportAsync();

	/// <summary>
	/// Indicates whether the view model is busy performing a long-running operation.
	/// </summary>
	public partial bool IsBusy { get; private set; }

	/// <summary>
	/// Indicates whether a mapping was edited that is not saved yet.
	/// </summary>
	public partial bool IsDirty { get; private set; }

	/// <summary>
	/// Gets what the screen is doing, e.g. how many entries can be grabbed.
	/// </summary>
	public partial string StatusMessage { get; private set; }

	/// <summary>
	/// Gets the number of entries that hold everything a <c>channels.xml</c> entry needs.
	/// </summary>
	public int CompleteCount
		=> Mappings.Count(mapping => mapping.IsComplete);

	/// <summary>
	/// Indicates whether a playlist with mapped entries is selected.
	/// </summary>
	public bool HasMappings
		=> Mappings.Count > 0;

	private bool CanSave
		=> !IsBusy && HasMappings;

	private bool CanExport
		=> !IsBusy && HasMappings;

	private bool CanApplyOption
		=> !IsBusy && SelectedMapping is not null && SelectedOption is not null;

	private bool CanApplySiteChannel
		=> !IsBusy && SelectedMapping is not null && SelectedSiteChannel is not null;

	[ActionCommand(CanExecute = nameof(CanRefreshSites), ExceptionHandler = nameof(OnError))]
	private Task RefreshSitesAsync()
		=> LoadSitesAsync(true);

	private bool CanRefreshSites
		=> !IsBusy;

	[ActionCommand(Name = "SearchSiteChannelsCommand", CanExecute = nameof(CanSearchSiteChannels), ExceptionHandler = nameof(OnError))]
	private Task RunSearchSiteChannelsAsync()
		=> LoadSiteChannelsAsync(1);

	private bool CanSearchSiteChannels
		=> !IsBusy && SelectedSite is not null;

	[ActionCommand(CanExecute = nameof(CanPreviousSiteChannelPage), ExceptionHandler = nameof(OnError))]
	private Task PreviousSiteChannelPageAsync()
		=> LoadSiteChannelsAsync(SiteChannelPageNumber - 1);

	private bool CanPreviousSiteChannelPage
		=> !IsBusy && HasPreviousSiteChannelPage;

	[ActionCommand(CanExecute = nameof(CanNextSiteChannelPage), ExceptionHandler = nameof(OnError))]
	private Task NextSiteChannelPageAsync()
		=> LoadSiteChannelsAsync(SiteChannelPageNumber + 1);

	private bool CanNextSiteChannelPage
		=> !IsBusy && HasNextSiteChannelPage;

	/// <summary>
	/// Loads the stored playlists, the selected one stays selected.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAsync(CancellationToken cancellationToken = default)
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
	/// Loads like <see cref="LoadAsync"/> and reports a failure instead of throwing.
	/// </summary>
	/// <remarks>
	/// Runs whenever the screen is shown, so unsaved mappings are kept instead of loaded over.
	/// </remarks>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadAndReportAsync()
	{
		try
		{
			if (!IsDirty)
				await LoadAsync().ConfigureAwait(true);

			await LoadSitesAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	/// <summary>
	/// Loads the mappings of the selected playlist, prefilled from the imported guides.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadMappingsAsync(CancellationToken cancellationToken = default)
	{
		Mappings.Clear();
		IsDirty = false;

		if (SelectedPlaylist is not { } playlist)
		{
			StatusMessage = string.Empty;
			return;
		}

		IsBusy = true;

		try
		{
			IReadOnlyList<GuideMappingResponse> mappings = await _guideService
				.GetMappingsAsync(playlist.Id, cancellationToken)
				.ConfigureAwait(true);

			foreach (GuideMappingResponse mapping in mappings)
			{
				GuideMappingViewModel row = new(mapping);
				row.PropertyChanged += OnMappingPropertyChanged;
				Mappings.Add(row);
			}

			RaiseCountsChanged();
			StatusMessage = Resources.GuideMappingStatus.FormatMessage(CompleteCount, Mappings.Count);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private async Task LoadMappingsAndReportAsync()
	{
		try
		{
			await LoadMappingsAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	[ActionCommand(CanExecute = nameof(CanSave), ExceptionHandler = nameof(OnError))]
	private async Task SaveAsync()
	{
		if (SelectedPlaylist is not { } playlist)
			return;

		IsBusy = true;

		try
		{
			int saved = await _guideService
				.SaveMappingsAsync(playlist.Id, Mappings.Select(mapping => mapping.ToResponse()))
				.ConfigureAwait(true);

			IsDirty = false;
			StatusMessage = Resources.GuideMappingsSaved.FormatMessage(saved);
			PublishStatus(StatusMessage);
		}
		finally
		{
			IsBusy = false;
		}
	}

	[ActionCommand(CanExecute = nameof(CanExport), ExceptionHandler = nameof(OnError))]
	private async Task ExportAsync()
	{
		if (SelectedPlaylist is not { } playlist)
			return;

		string? filePath = await _fileDialogService
			.ShowSaveFileDialogAsync(ChannelsFilter, Resources.GuideExportTitle, ChannelsFileName)
			.ConfigureAwait(true);

		if (filePath is null)
			return;

		IsBusy = true;

		try
		{
			int written = await _guideService
				.ExportAsync(playlist.Id, filePath, Mappings.Select(mapping => mapping.ToResponse()))
				.ConfigureAwait(true);

			StatusMessage = Resources.GuideExported.FormatMessage(written, filePath);
			PublishStatus(StatusMessage);
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Fills the rows from a <c>channels.xml</c>, they are stored with the next save.
	/// </summary>
	/// <remarks>
	/// A channel matches a row by its XMLTV identifier, otherwise by its name; when several channels
	/// match a row, the first one of the file wins. A channel without a site or a site identifier
	/// is skipped, so it cannot empty a row.
	/// </remarks>
	[ActionCommand(CanExecute = nameof(CanExport), ExceptionHandler = nameof(OnError))]
	private async Task ImportAsync()
	{
		string? filePath = await _fileDialogService
			.ShowOpenFileDialogAsync(ChannelsFilter, Resources.GuideImportTitle)
			.ConfigureAwait(true);

		if (filePath is null)
			return;

		IsBusy = true;

		try
		{
			IReadOnlyList<Channel> channels = await _guideService
				.ReadChannelsAsync(filePath)
				.ConfigureAwait(true);

			Dictionary<string, Channel> byXmltvId = new(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, Channel> byName = new(StringComparer.OrdinalIgnoreCase);

			foreach (Channel channel in channels)
			{
				// The file is read as it is, a required attribute it leaves out comes back as null.
				if (string.IsNullOrWhiteSpace(channel.Site) || string.IsNullOrWhiteSpace(channel.SiteId))
					continue;

				if (!string.IsNullOrWhiteSpace(channel.XmltvId))
					byXmltvId.TryAdd(channel.XmltvId.Trim(), channel);

				if (!string.IsNullOrWhiteSpace(channel.Value))
					byName.TryAdd(channel.Value.Trim(), channel);
			}

			HashSet<Channel> used = [];
			int filled = 0;

			foreach (GuideMappingViewModel row in Mappings)
			{
				if (FindChannel(row, byXmltvId, byName) is not { } channel)
					continue;

				row.Apply(channel);
				used.Add(channel);
				filled++;
			}

			StatusMessage = Resources.GuideImported.FormatMessage(filled, channels.Count - used.Count, filePath);
			PublishStatus(StatusMessage);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private static Channel? FindChannel(GuideMappingViewModel row, Dictionary<string, Channel> byXmltvId, Dictionary<string, Channel> byName)
		=> Find(byXmltvId, row.XmltvId) ?? Find(byXmltvId, row.EntryKey) ?? Find(byName, row.Title) ?? Find(byName, row.DisplayName);

	private static Channel? Find(Dictionary<string, Channel> channels, string? key)
		=> !string.IsNullOrWhiteSpace(key) && channels.TryGetValue(key.Trim(), out Channel? channel) ? channel : null;

	/// <summary>
	/// Loads the sites the program guides are grabbed from, once per screen unless a fresh read is
	/// asked for.
	/// </summary>
	/// <param name="force">Reads the sites again although they were read before.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadSitesAsync(bool force = false, CancellationToken cancellationToken = default)
	{
		if (_sitesLoaded && !force)
			return;

		IsBusy = true;

		try
		{
			IReadOnlyList<GuideSiteResponse> sites = await _guideService
				.GetSitesAsync(cancellationToken)
				.ConfigureAwait(true);

			SelectedSite = null;
			Sites.Clear();

			foreach (GuideSiteResponse site in sites)
				Sites.Add(site);

			_sitesLoaded = true;
			SiteStatusMessage = Resources.GuideSitesStatus.FormatMessage(Sites.Count);
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Loads the guides the catalog knows for the selected row.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadOptionsAsync(CancellationToken cancellationToken = default)
	{
		SelectedOption = null;
		Options.Clear();

		if (SelectedMapping?.Channel is not { Length: > 0 } channel)
		{
			OptionsStatusMessage = Resources.GuideNoOptions;
			return;
		}

		IsBusy = true;

		try
		{
			IReadOnlyList<GuideOptionResponse> options = await _guideService
				.GetOptionsAsync(channel, SelectedMapping.Feed, cancellationToken)
				.ConfigureAwait(true);

			foreach (GuideOptionResponse option in options)
				Options.Add(option);

			// The guide the row holds is picked, so the list shows where the row stands.
			SelectedOption = Options.FirstOrDefault(IsApplied) ?? Options.FirstOrDefault();
			OptionsStatusMessage = Options.Count is 0
				? Resources.GuideNoOptions
				: Resources.GuideOptionsStatus.FormatMessage(Options.Count);
		}
		finally
		{
			IsBusy = false;
		}
	}

	/// <summary>
	/// Loads a page of the guides the selected site holds.
	/// </summary>
	/// <param name="pageNumber">The page to show, the first page is page one.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	public async Task LoadSiteChannelsAsync(int pageNumber, CancellationToken cancellationToken = default)
	{
		SelectedSiteChannel = null;
		SiteChannels.Clear();

		if (SelectedSite is not { } site)
		{
			SiteChannelPageNumber = 1;
			SiteChannelTotalPages = 0;
			return;
		}

		IsBusy = true;

		try
		{
			IPagedList<GuideOptionResponse> guides = await _guideService
				.SearchSiteChannelsAsync(
					new GuideSiteSearchQuery
					{
						Site = site.Site,
						SearchText = SiteSearchText,
						PageNumber = pageNumber,
						PageSize = SiteChannelPageSize
					},
					cancellationToken)
				.ConfigureAwait(true);

			foreach (GuideOptionResponse guide in guides)
				SiteChannels.Add(guide);

			SiteChannelPageNumber = guides.MetaData.CurrentPage;
			SiteChannelTotalPages = guides.MetaData.TotalPages;
			SiteStatusMessage = Resources.GuideSitePageStatus.FormatMessage(SiteChannelPageNumber, SiteChannelTotalPages, guides.MetaData.TotalCount);
		}
		finally
		{
			IsBusy = false;
		}
	}

	private async Task LoadOptionsAndReportAsync()
	{
		try
		{
			await LoadOptionsAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	private async Task LoadSiteChannelsAndReportAsync(int pageNumber)
	{
		try
		{
			await LoadSiteChannelsAsync(pageNumber).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			OnError(exception);
		}
	}

	[ActionCommand(CanExecute = nameof(CanApplyOption))]
	private void ApplyOption()
	{
		if (SelectedMapping is not { } mapping || SelectedOption is not { } option)
			return;

		mapping.Apply(option);
		StatusMessage = Resources.GuideMappingStatus.FormatMessage(CompleteCount, Mappings.Count);
	}

	[ActionCommand(CanExecute = nameof(CanApplySiteChannel))]
	private void ApplySiteChannel()
	{
		if (SelectedMapping is not { } mapping || SelectedSiteChannel is not { } option)
			return;

		mapping.Apply(option);
		StatusMessage = Resources.GuideMappingStatus.FormatMessage(CompleteCount, Mappings.Count);
	}

	/// <summary>
	/// Indicates whether the row already holds what the guide says.
	/// </summary>
	private bool IsApplied(GuideOptionResponse option)
		=> SelectedMapping is { } mapping
		&& string.Equals(option.Site, mapping.Site, StringComparison.OrdinalIgnoreCase)
		&& string.Equals(option.SiteId, mapping.SiteId, StringComparison.OrdinalIgnoreCase);

	private void OnMappingPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		IsDirty = true;

		if (e.PropertyName is nameof(GuideMappingViewModel.IsComplete))
			RaiseCountsChanged();
	}

	private void RaiseCountsChanged()
	{
		RaisePropertyChanged(nameof(CompleteCount));
		RaisePropertyChanged(nameof(HasMappings));
	}

	private void RaiseCommandStatesChanged()
	{
		_saveCommand?.RaiseCanExecuteChanged();
		_exportCommand?.RaiseCanExecuteChanged();
		_importCommand?.RaiseCanExecuteChanged();
		_applyOptionCommand?.RaiseCanExecuteChanged();
		_applySiteChannelCommand?.RaiseCanExecuteChanged();
		_refreshSitesCommand?.RaiseCanExecuteChanged();
		_searchSiteChannelsCommand?.RaiseCanExecuteChanged();
		_previousSiteChannelPageCommand?.RaiseCanExecuteChanged();
		_nextSiteChannelPageCommand?.RaiseCanExecuteChanged();
	}

	private void PublishStatus(string message)
		=> _eventService.Publish(new DelayedStatusChangedEvent(message));

	private void OnError(Exception exception)
		=> _eventService.Publish(new ErrorOccuredEvent(Resources.GuideOperationFailed, exception));
}
