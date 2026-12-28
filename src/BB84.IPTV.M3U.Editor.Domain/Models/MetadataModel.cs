// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Domain.Models;

/// <summary>
/// Represents metadata associated with an M3U entry.
/// </summary>
[GenerateNotifications]
public sealed partial class MetadataModel : IMetadata
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MetadataModel"/> class.
	/// </summary>
	public MetadataModel()
	{ }

	/// <summary>
	/// Initializes a new instance of the <see cref="MetadataModel"/> class.
	/// </summary>
	/// <param name="metadata">The metadata to copy values from.</param>
	public MetadataModel(IMetadata metadata)
	{
		Censored = metadata.Censored;
		Radio = metadata.Radio;
		TvgId = metadata.TvgId;
		TvgName = metadata.TvgName;
		TvgLogo = metadata.TvgLogo;
		GroupId = metadata.GroupId;
		GroupTitle = metadata.GroupTitle;
		AdditionalAttributes = metadata.AdditionalAttributes;
	}

	/// <inheritdoc/>
	public partial bool Censored { get; set; }

	/// <inheritdoc/>
	public partial bool Radio { get; set; }

	/// <inheritdoc/>
	public partial string? TvgId { get; set; }

	/// <inheritdoc/>
	public partial string? TvgName { get; set; }

	/// <inheritdoc/>
	public partial string? TvgLogo { get; set; }

	/// <inheritdoc/>
	public partial string? GroupId { get; set; }

	/// <inheritdoc/>
	public partial string? GroupTitle { get; set; }

	/// <inheritdoc/>
	public partial string? AdditionalAttributes { get; set; }
}
