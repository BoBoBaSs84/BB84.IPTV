// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.ComponentModel.DataAnnotations;

using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Enumerators;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Domain.Models;

/// <summary>
/// Represents an M3U playlist, which can contain multiple entries with associated metadata.
/// </summary>
[GenerateNotifications]
public sealed partial class PlaylistModel : IPlaylist
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PlaylistModel"/> class.
	/// </summary>
	public PlaylistModel()
		=> Entries = [];

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaylistModel"/> class.
	/// </summary>
	public PlaylistModel(IPlaylist playlist, IEnumerable<IEntry>? entries = null)
	{
		UrlTvg = playlist.UrlTvg;
		Cache = playlist.Cache;
		Deinterlace = playlist.Deinterlace;
		Refresh = playlist.Refresh;
		AdditionalAttributes = playlist.AdditionalAttributes;
		Entries = entries?.Select(entry => new EntryModel(entry)).ToList() ?? [];
	}

	/// <inheritdoc/>
	public partial string? UrlTvg { get; set; }

	/// <inheritdoc/>
	/// <remarks>
	/// Set to 0 if not specified.
	/// </remarks>
	[Range(0, int.MaxValue)]
	public partial int Cache { get; set; }

	/// <inheritdoc/>
	public partial Deinterlace Deinterlace { get; set; }

	/// <inheritdoc/>
	/// <remarks>
	/// Set to 0 if not specified.
	/// </remarks>
	[Range(0, int.MaxValue)]
	public partial int Refresh { get; set; }

	/// <inheritdoc/>
	public partial string? AdditionalAttributes { get; set; }

	/// <inheritdoc/>
	public IEnumerable<EntryModel> Entries { get; }
}
