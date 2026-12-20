// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.Eventing;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Presentation.Services;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Events;
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;

using Microsoft.Extensions.Hosting;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents the main view model of the application.
/// </summary>
[GenerateNotifications(fields: false)]
public sealed partial class MainViewModel : ViewModelBase, INavigateable
{
	private readonly IEventService _eventService;
	private readonly IHostEnvironment _hostEnvironment;
	private readonly INotificationService _notificationService;
	private readonly IUserService _userService;
	private StatusChangedEvent? _currentStatus;

	/// <summary>
	/// Initializes a new instance of the <see cref="MainViewModel"/> class.
	/// </summary>
	/// <param name="eventService">The event service instance to use.</param>
	/// <param name="hostEnvironment">The host environment instance to use.</param>
	/// <param name="notificationService">The notification service instance to use.</param>
	/// <param name="userService">The user service instance to use.</param>
	/// <param name="navigationService">The navigation service instance to use.</param>
	public MainViewModel(IEventService eventService, IHostEnvironment hostEnvironment, INotificationService notificationService, IUserService userService, INavigationService navigationService)
	{
		_eventService = eventService;
		_hostEnvironment = hostEnvironment;
		_notificationService = notificationService;
		_userService = userService;
		_applicationTitle = $"{_hostEnvironment.ApplicationName} - {_hostEnvironment.EnvironmentName}";
		_statusText = string.Empty;
		_progressBarMaximum = 100;

		NavigationService = navigationService;

		_eventService.Subscribe<StatusChangedEvent>(OnStatusChanged);
		_eventService.Subscribe<DelayedStatusChangedEvent>(OnStatusChanged);
		_eventService.Subscribe<ProgressChangedEvent>(OnProgressChanged);
		_eventService.Subscribe<LanguageChangedEvent>(OnLanguageChanged);
		_eventService.Subscribe<DataPathsChangedEvent>(OnDataPathsChanged);
	}

	/// <summary>
	/// The application title for the main window.
	/// </summary>
	public partial string ApplicationTitle { get; private set; }

	/// <summary>
	/// The current user.
	/// </summary>
	public string CurrentUser
		=> $"{_userService.Domain}\\{_userService.Name}@{_userService.Machine}";

	/// <summary>
	/// Gets or sets the status text for the main window.
	/// </summary>
	public partial string StatusText { get; private set; }

	/// <summary>
	/// Gets or sets the value of the progress bar.
	/// </summary>
	public partial int ProgressBarValue { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the progress bar is visible.
	/// </summary>
	public partial bool ProgressBarVisible { get; set; }

	/// <summary>
	/// Gets or sets the maximum value of the progress bar.
	/// </summary>
	public partial int ProgressBarMaximum { get; set; }

	/// <summary>
	/// Gets or sets the minimum value of the progress bar.
	/// </summary>
	public partial int ProgressBarMinimum { get; set; }

	/// <summary>
	/// Gets the navigation service for navigating between view models.
	/// </summary>
	public INavigationService NavigationService { get; }

	[ActionCommand(Name = nameof(ShowAboutControl))]
	private void ShowAbout()
		=> NavigationService.NavigateTo<AboutViewModel>();

	[ActionCommand]
	private async Task ExitApplicationAsync()
	{
		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.ExitApplicationQuestion)
			.ConfigureAwait(true);

		if (result == NotificationResult.Yes)
			_eventService.Publish(new ExitRequestedEvent());
	}

	[ActionCommand]
	private void OpenSettings()
		=> NavigationService.NavigateTo<SettingsViewModel>();

	private void OnStatusChanged(StatusChangedEvent @event)
		=> Invoke(() => ChangeStatus(@event));

	private void ChangeStatus(StatusChangedEvent @event)
	{
		_currentStatus = @event;
		StatusText = @event.Text;

		if (@event.AutoClear)
		{
			_ = Task.Delay(@event.Duration)
				.ContinueWith(_ => Invoke(() => ClearStatus(@event)), TaskScheduler.Default);
		}
	}

	private void ClearStatus(StatusChangedEvent @event)
	{
		// Compare the event, not the text: the same message can be shown twice in a row.
		if (ReferenceEquals(_currentStatus, @event))
			StatusText = string.Empty;
	}

	private void OnProgressChanged(ProgressChangedEvent @event)
		=> Invoke(() => ChangeProgress(@event));

	private void ChangeProgress(ProgressChangedEvent @event)
	{
		ProgressBarMaximum = @event.Maximum;
		ProgressBarMinimum = @event.Minimum;
		ProgressBarValue = @event.Value;
		ProgressBarVisible = @event.Value is > 0 and < 100;
	}

	private async void OnLanguageChanged(LanguageChangedEvent @event)
	{
		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.ChangedLanguageRestartApplicationQuestion)
			.ConfigureAwait(true);

		if (result == NotificationResult.Yes)
			_eventService.Publish(new RestartRequestedEvent());
	}

	private async void OnDataPathsChanged(DataPathsChangedEvent @event)
	{
		NotificationResult result = await _notificationService
			.ShowQuestionAsync(Resources.ChangedDataPathsRestartApplicationQuestion)
			.ConfigureAwait(true);

		if (result == NotificationResult.Yes)
			_eventService.Publish(new RestartRequestedEvent());
	}
}
