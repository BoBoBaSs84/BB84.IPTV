// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Settings.Base;
using BB84.SourceGenerators.Attributes;

using Microsoft.Extensions.Logging;

namespace BB84.IPTV.M3U.Editor.Application.Settings;

/// <summary>
/// Represents the general settings of the application, which include various configuration options
/// that affect the overall behavior of the application.
/// </summary>
[GenerateNotifications(fields: false)]
public sealed partial class GeneralSettings : SettingsBase
{
	/// <summary>
	/// Initializes a new instance of the <see cref="GeneralSettings"/> class with the default values.
	/// </summary>
	public GeneralSettings()
	{
		AutoSave = true;
		AutoSaveInterval = 15;
		LogLevel = LogLevel.Error;
		Language = Language.English;
	}

	/// <summary>
	/// Gets or sets a value indicating whether the application should automatically save changes at regular
	/// intervals.
	/// </summary>
	[GenerateIniFileValue]
	public partial bool AutoSave { get; set; }

	/// <summary>
	/// Gets or sets the interval, in minutes, at which the application should automatically save changes if
	/// auto-saving is enabled.
	/// </summary>
	[GenerateIniFileValue]
	public partial int AutoSaveInterval { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether logging is enabled for the application, allowing for the recording
	/// of events and errors to assist with troubleshooting and monitoring.
	/// </summary>
	[GenerateIniFileValue]
	public partial bool EnableLogging { get; set; }

	/// <summary>
	/// Gets or sets the log level for the application, determining the severity of events that should be recorded
	/// in the log.
	/// </summary>
	[GenerateIniFileValue]
	public partial LogLevel LogLevel { get; set; }

	/// <summary>
	/// Gets or sets the language for the application, allowing users to select their preferred language for the
	/// user interface.
	/// </summary>
	[GenerateIniFileValue]
	public partial Language Language { get; set; }
}
