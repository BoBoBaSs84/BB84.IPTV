// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.Eventing;

namespace BB84.IPTV.M3U.Editor.Application.Events;

/// <summary>
/// Represents the moment a screen saved a stored playlist, so a screen that holds a copy of its own
/// does not write the older version back.
/// </summary>
/// <param name="source">The screen that saved the playlist.</param>
/// <param name="playlistId">The identifier of the stored playlist.</param>
/// <param name="name">The saved name.</param>
/// <param name="entryCount">The saved number of entries.</param>
public sealed class PlaylistSavedEvent(object source, int playlistId, string name, int entryCount) : Event
{
	/// <summary>
	/// Gets the screen that saved the playlist, which knows the saved version already.
	/// </summary>
	public object Source => source;

	/// <summary>
	/// Gets the identifier of the stored playlist.
	/// </summary>
	public int PlaylistId => playlistId;

	/// <summary>
	/// Gets the saved name.
	/// </summary>
	public string Name => name;

	/// <summary>
	/// Gets the saved number of entries.
	/// </summary>
	public int EntryCount => entryCount;
}
