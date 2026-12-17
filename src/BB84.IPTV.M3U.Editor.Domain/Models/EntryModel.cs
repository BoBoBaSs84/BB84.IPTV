// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Domain.Models;

/// <summary>
/// Represents a media track entry in an M3U playlist.
/// </summary>
[GenerateNotifications(partialMethods: true)]
[GenerateValidator]
public sealed partial class EntryModel : IEntry, INotifyDataErrorInfo
{
	/// <summary>
	/// Initializes a new instance of the <see cref="EntryModel"/> class.
	/// </summary>
	/// <param name="title">The title of the entry.</param>
	/// <param name="filePath">The file path or URL of the entry.</param>
	/// <param name="duration">The duration of the entry in seconds.</param>
	/// <param name="grouping">The grouping/category of the entry.</param>
	/// <param name="metadata">The metadata associated with the entry.</param>
	public EntryModel(string title, string filePath, int duration = -1, string? grouping = null, IMetadata? metadata = null)
	{
		Duration = duration;
		Title = title;
		FilePath = filePath;
		Grouping = grouping;
		Metadata = metadata ?? new MetadataModel();
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EntryModel"/> class.
	/// </summary>
	/// <param name="entry">The entry to copy values from.</param>
	public EntryModel(IEntry entry)
	{
		Duration = entry.Duration;
		Title = entry.Title;
		FilePath = entry.FilePath;
		Grouping = entry.Grouping;
		Directives = entry.Directives;
		Channel = entry.Channel;
		Feed = entry.Feed;
		Metadata = new MetadataModel(entry.Metadata);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The default value is -1, indicating an unknown duration.
	/// </remarks>
	public partial int Duration { get; set; }

	/// <inheritdoc/>
	public partial string Title { get; set; }

	/// <inheritdoc/>
	/// <remarks>
	/// Required, an entry without a link cannot be played.
	/// </remarks>
	[Required(AllowEmptyStrings = false)]
	public partial string FilePath { get; set; }

	/// <inheritdoc/>
	public partial string? Grouping { get; set; }

	/// <inheritdoc/>
	public partial string? Directives { get; set; }

	/// <inheritdoc/>
	public partial string? Channel { get; set; }

	/// <inheritdoc/>
	public partial string? Feed { get; set; }

	/// <inheritdoc/>
	public IMetadata Metadata { get; }

	/// <inheritdoc/>
	public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

	/// <inheritdoc/>
	public bool HasErrors
		=> Validate().Count > 0;

	/// <inheritdoc/>
	public IEnumerable GetErrors(string? propertyName)
		=> string.IsNullOrEmpty(propertyName) ? Validate().SelectMany(entry => entry.Value) : Validate(propertyName);

	partial void OnFilePathChanged(string value)
		=> ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(FilePath)));
}
