// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Contracts.Requests;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.Settings;

/// <summary>
/// Represents the settings of the logo cache, which say how an export writes the <c>tvg-logo</c>
/// of an entry whose logo is cached.
/// </summary>
[GenerateNotifications(fields: false)]
public sealed partial class LogoSettings
{
	private int _maxParallelDownloads;

	/// <summary>
	/// Initializes a new instance of the <see cref="LogoSettings"/> class with the default values.
	/// </summary>
	public LogoSettings()
	{
		UseLocalPathsOnExport = true;
		ExportPathStyle = LogoPathStyle.Absolute;
		MaxParallelDownloads = 4;
		LoadRemoteLogos = true;
	}

	/// <summary>
	/// Gets or sets a value indicating whether an export writes the cached file instead of the URL
	/// the logo was downloaded from.
	/// </summary>
	[GenerateIniFileValue]
	public partial bool UseLocalPathsOnExport { get; set; }

	/// <summary>
	/// Gets or sets how the path of a cached logo is written on export.
	/// </summary>
	[GenerateIniFileValue]
	public partial LogoPathStyle ExportPathStyle { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the playlist editor downloads a logo that is neither
	/// cached nor a local file, to show it. The image is kept in memory only.
	/// </summary>
	[GenerateIniFileValue]
	public partial bool LoadRemoteLogos { get; set; }

	/// <summary>
	/// Gets or sets how many logos are downloaded at once, kept between one and
	/// <see cref="LogoCacheRequest.MaxParallelLimit"/>.
	/// </summary>
	[GenerateIniFileValue]
	public int MaxParallelDownloads
	{
		get => _maxParallelDownloads;
		set
		{
			int clamped = Math.Clamp(value, 1, LogoCacheRequest.MaxParallelLimit);
			if (_maxParallelDownloads == clamped)
				return;

			RaisePropertyChanging(nameof(MaxParallelDownloads));
			_maxParallelDownloads = clamped;
			RaisePropertyChanged(nameof(MaxParallelDownloads));
		}
	}
}
