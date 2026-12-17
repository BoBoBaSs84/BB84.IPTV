// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Settings.Base;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.Settings;

/// <summary>
/// Represents the database settings of the application, which include configuration options related to database operations,
/// such as command timeout and maximum batch size for bulk operations.
/// </summary>
[GenerateNotifications(fields: false)]
public sealed partial class DatabaseSettings : SettingsBase
{
	/// <summary>
	/// Initializes a new instance of the <see cref="DatabaseSettings"/> class with the default values.
	/// </summary>
	public DatabaseSettings()
	{
		CommandTimeout = 30;
		MaxBatchSize = 500;
		UpdateIntervalDays = 7;
	}

	/// <summary>
	/// Gets or sets the command timeout for database operations, which specifies the maximum amount of time (in seconds)
	/// that a database command is allowed to execute before being terminated.
	/// </summary>
	[GenerateIniFileValue]
	public partial int CommandTimeout { get; set; }

	/// <summary>
	/// Gets or sets the maximum batch size for database operations, which determines the number of records
	/// that can be processed in a single batch when performing bulk operations, such as inserts, updates, or deletes.
	/// </summary>
	[GenerateIniFileValue]
	public partial int MaxBatchSize { get; set; }

	/// <summary>
	/// Gets or sets whether a catalog that is older than <see cref="UpdateIntervalDays"/> is updated
	/// at the start of the application without asking.
	/// </summary>
	[GenerateIniFileValue]
	public partial bool AutoUpdate { get; set; }

	/// <summary>
	/// Gets or sets after how many days the application offers to update the catalog, counted from
	/// the last time it was read. A value of zero switches the check off.
	/// </summary>
	[GenerateIniFileValue]
	public partial int UpdateIntervalDays { get; set; }
}
