// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents a user defined channel in the custom channel list, editable in the detail panel.
/// </summary>
[GenerateNotifications(fields: false)]
public sealed partial class CustomChannelViewModel : ViewModelBase
{
	private (string Name, string Url, string? GroupTitle, string? TvgId, string? TvgLogo) _stored;

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomChannelViewModel"/> class.
	/// </summary>
	/// <param name="channel">The stored custom channel.</param>
	public CustomChannelViewModel(CustomChannelResponse channel)
	{
		ArgumentNullException.ThrowIfNull(channel);

		Id = channel.Id;
		_name = channel.Name;
		_url = channel.Url;
		_groupTitle = channel.GroupTitle;
		_tvgId = channel.TvgId;
		_tvgLogo = channel.TvgLogo;
		_stored = Values;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CustomChannelViewModel"/> class, for a channel
	/// that has not been stored yet.
	/// </summary>
	/// <param name="name">The suggested name of the channel.</param>
	public CustomChannelViewModel(string name)
	{
		Id = 0;
		_name = name;
		_url = string.Empty;
	}

	/// <summary>
	/// Gets the identifier of the stored custom channel, <c>0</c> as long as it is not stored.
	/// </summary>
	public int Id { get; private set; }

	/// <summary>
	/// Indicates whether the channel has not been stored yet.
	/// </summary>
	public bool IsNew
		=> Id is 0;

	/// <summary>
	/// Indicates whether the channel holds something that is not stored yet.
	/// </summary>
	public bool IsDirty
		=> IsNew || Values != _stored;

	private (string Name, string Url, string? GroupTitle, string? TvgId, string? TvgLogo) Values
		=> (Name, Url, GroupTitle, TvgId, TvgLogo);

	/// <summary>
	/// Gets or sets the name of the channel.
	/// </summary>
	[AlsoNotify(nameof(IsValid))]
	public partial string Name { get; set; }

	/// <summary>
	/// Gets or sets the link to the media source, any URL scheme is allowed.
	/// </summary>
	[AlsoNotify(nameof(IsValid))]
	public partial string Url { get; set; }

	/// <summary>
	/// Gets or sets the group title (<c>group-title</c>).
	/// </summary>
	public partial string? GroupTitle { get; set; }

	/// <summary>
	/// Gets or sets the TV guide identifier (<c>tvg-id</c>).
	/// </summary>
	public partial string? TvgId { get; set; }

	/// <summary>
	/// Gets or sets the logo URL or file path (<c>tvg-logo</c>).
	/// </summary>
	public partial string? TvgLogo { get; set; }

	/// <summary>
	/// Indicates whether the channel can be stored as it is.
	/// </summary>
	public bool IsValid
		=> !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Url);

	/// <summary>
	/// Creates the stored representation of the channel.
	/// </summary>
	/// <returns>The custom channel as it is edited.</returns>
	public CustomChannelResponse ToResponse() => new()
	{
		Id = Id,
		Name = Name.Trim(),
		Url = Url.Trim(),
		GroupTitle = GroupTitle,
		TvgId = TvgId,
		TvgLogo = TvgLogo
	};

	/// <summary>
	/// Takes over the identifier the channel is stored under, its values count as stored from now on.
	/// </summary>
	/// <param name="id">The identifier of the stored custom channel.</param>
	public void MarkStored(int id)
	{
		Id = id;
		_stored = Values;
		RaisePropertyChanged(nameof(Id));
		RaisePropertyChanged(nameof(IsNew));
	}
}
