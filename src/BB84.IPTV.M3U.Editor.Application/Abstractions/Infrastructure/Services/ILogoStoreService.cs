// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
namespace BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;

/// <summary>
/// Represents the store that holds the downloaded logo files.
/// </summary>
/// <remarks>
/// The files live below the per-user application data directory, one folder per iptv-org channel.
/// </remarks>
public interface ILogoStoreService
{
	/// <summary>
	/// Writes a downloaded logo to the store, replacing the file that is there.
	/// </summary>
	/// <param name="channel">The iptv-org channel identifier, it names the folder.</param>
	/// <param name="fileName">The name of the file, it is made safe for the file system.</param>
	/// <param name="content">The downloaded file.</param>
	/// <param name="cancellationToken">The cancellation token, for cancelling the operation if needed.</param>
	/// <returns>The full path of the written file.</returns>
	Task<string> SaveAsync(string channel, string fileName, byte[] content, CancellationToken cancellationToken = default);

	/// <summary>
	/// Indicates whether the file at <paramref name="path"/> is there.
	/// </summary>
	/// <param name="path">The full path of the file.</param>
	/// <returns><see langword="true"/> if the file exists.</returns>
	bool Exists(string? path);

	/// <summary>
	/// Deletes one cached file, so a logo the catalog no longer knows leaves nothing behind.
	/// </summary>
	/// <remarks>
	/// A path outside the logo directory is refused, and a file that is already gone counts as
	/// deleted by someone else.
	/// </remarks>
	/// <param name="path">The full path of the file.</param>
	/// <returns><see langword="true"/> if a file was deleted.</returns>
	bool Delete(string? path);

	/// <summary>
	/// Deletes the cached files at <paramref name="paths"/> and the channel folders they leave empty.
	/// </summary>
	/// <remarks>
	/// Each path goes through <see cref="Delete(string?)"/>, so foreign files in the logo directory
	/// and the directory itself stay.
	/// </remarks>
	/// <param name="paths">The full paths of the cached files the catalog knows.</param>
	/// <returns>The number of deleted files.</returns>
	int Clear(IEnumerable<string?> paths);

	/// <summary>
	/// Writes a custom logo to the custom-logo directory, replacing the file that is there.
	/// </summary>
	/// <param name="folder">The folder of the logo, the <c>tvg-id</c> of the entry or a hash of the URL.</param>
	/// <param name="fileName">The name of the file, it is made safe for the file system.</param>
	/// <param name="content">The downloaded file.</param>
	/// <param name="cancellationToken">The cancellation token, for cancelling the operation if needed.</param>
	/// <returns>The full path of the written file.</returns>
	Task<string> SaveCustomAsync(string folder, string fileName, byte[] content, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the files of the custom-logo directory.
	/// </summary>
	/// <returns>The full paths of the custom logos, empty if the directory does not exist.</returns>
	IReadOnlyList<string> GetCustomFiles();

	/// <summary>
	/// Indicates whether <paramref name="path"/> lies in the custom-logo directory.
	/// </summary>
	/// <param name="path">The path to check.</param>
	/// <returns><see langword="true"/> if the path is a custom logo.</returns>
	bool IsCustom(string? path);

	/// <summary>
	/// Deletes one custom logo and the folder it leaves empty.
	/// </summary>
	/// <remarks>
	/// A path outside the custom-logo directory is refused.
	/// </remarks>
	/// <param name="path">The full path of the file.</param>
	/// <returns><see langword="true"/> if a file was deleted.</returns>
	bool DeleteCustom(string? path);
}