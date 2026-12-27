// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;

namespace BB84.IPTV.M3U.Editor.Infrastructure.Services;

/// <summary>
/// Represents the store that holds the downloaded logo files.
/// </summary>
/// <remarks>
/// The files live in the logo directory the <see cref="IPathService"/> provides, one folder per
/// channel, so a channel keeps its logos together. The directory is user-configurable and may hold
/// foreign files, so only the files the catalog knows are ever deleted.
/// </remarks>
/// <param name="pathService">The service that provides the file system locations of the application.</param>
/// <param name="providerService">The provider service used for file access.</param>
internal sealed class LogoStoreService(IPathService pathService, IProviderService providerService) : ILogoStoreService
{
	public Task<string> SaveAsync(string channel, string fileName, byte[] content, CancellationToken cancellationToken = default)
		=> SaveToAsync(pathService.LogoDirectory, channel, fileName, content, cancellationToken);

	public bool Exists(string? path)
		=> !string.IsNullOrWhiteSpace(path) && providerService.File.Exists(path);

	public bool Delete(string? path)
	{
		// A path of an earlier logo directory is none of our business any more.
		if (!Exists(path) || !IsBelow(path!, pathService.LogoDirectory))
			return false;

		providerService.File.Delete(providerService.Path.GetFullPath(path!));

		return true;
	}

	public Task<string> SaveCustomAsync(string folder, string fileName, byte[] content, CancellationToken cancellationToken = default)
		=> SaveToAsync(pathService.CustomLogoDirectory, folder, fileName, content, cancellationToken);

	public IReadOnlyList<string> GetCustomFiles()
		=> providerService.Directory.Exists(pathService.CustomLogoDirectory)
			? [.. providerService.Directory.EnumerateFiles(pathService.CustomLogoDirectory, "*", SearchOption.AllDirectories)]
			: [];

	public bool IsCustom(string? path)
		=> !string.IsNullOrWhiteSpace(path) && IsBelow(path, pathService.CustomLogoDirectory);

	public bool DeleteCustom(string? path)
	{
		if (!Exists(path) || !IsCustom(path))
			return false;

		string fullPath = providerService.Path.GetFullPath(path!);
		providerService.File.Delete(fullPath);

		// The folder goes once it is empty, the custom-logo directory itself always stays.
		string? directory = providerService.Path.GetDirectoryName(fullPath);
		if (directory is not null
			&& IsBelow(directory, pathService.CustomLogoDirectory)
			&& !providerService.Directory.EnumerateFileSystemEntries(directory).Any())
			providerService.Directory.Delete(directory);

		return true;
	}

	public int Clear(IEnumerable<string?> paths)
	{
		ArgumentNullException.ThrowIfNull(paths);

		string root = providerService.Path.GetFullPath(pathService.LogoDirectory);
		int deleted = 0;

		foreach (string? path in paths)
		{
			if (!Delete(path))
				continue;

			deleted++;

			// The channel folder goes once it is empty, the logo directory itself always stays.
			string? directory = providerService.Path.GetDirectoryName(providerService.Path.GetFullPath(path!));
			if (directory is not null
				&& !string.Equals(directory, root, StringComparison.OrdinalIgnoreCase)
				&& !providerService.Directory.EnumerateFileSystemEntries(directory).Any())
				providerService.Directory.Delete(directory);
		}

		return deleted;
	}

	private async Task<string> SaveToAsync(string root, string folder, string fileName, byte[] content, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
		ArgumentNullException.ThrowIfNull(content);

		string directory = providerService.Path.Combine(root, MakeSafe(folder));
		_ = providerService.Directory.CreateDirectory(directory);

		string filePath = providerService.Path.Combine(directory, MakeSafe(fileName));

		await providerService.File
			.WriteAllBytesAsync(filePath, content, cancellationToken)
			.ConfigureAwait(false);

		return filePath;
	}

	/// <summary>
	/// Indicates whether <paramref name="path"/> lies below <paramref name="root"/>, not the root itself.
	/// </summary>
	private bool IsBelow(string path, string root)
	{
		string fullPath = providerService.Path.GetFullPath(path);
		string directory = providerService.Path.GetFullPath(root);

		return fullPath.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Replaces the characters a file system does not take, e.g. the <c>@</c> separator is fine but
	/// a slash in a channel identifier is not.
	/// </summary>
	private string MakeSafe(string name)
	{
		char[] invalid = providerService.Path.GetInvalidFileNameChars();
		string safe = new([.. name.Select(character => invalid.Contains(character) ? '_' : character)]);

		return safe.Trim().Trim('.') is { Length: > 0 } trimmed ? trimmed : "unnamed";
	}
}