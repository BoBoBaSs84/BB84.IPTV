// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.EntityFrameworkCore.Repositories.Abstractions;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Application.Contracts.Queries;
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Enumerators;
using BB84.IPTV.M3U.Editor.Application.Extensions;
using BB84.IPTV.M3U.Editor.Application.Features;
using BB84.IPTV.M3U.Editor.Application.Common;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Application.Settings;
using BB84.IPTV.M3U.Editor.Domain.Entities;
using BB84.IPTV.M3U.Editor.Domain.Models;

using Microsoft.Extensions.DependencyInjection;

namespace BB84.IPTV.M3U.Editor.Application.Services;

/// <summary>
/// Represents the service that stores playlists in the database and imports and exports them as M3U files.
/// </summary>
/// <param name="serviceScopeFactory">The scope factory used to resolve the scoped repository service per call.</param>
/// <param name="providerService">The provider service used for file access.</param>
/// <param name="serializerService">The serializer used to read and write M3U content.</param>
/// <param name="logoService">The service that knows which logos are cached and stores custom logos.</param>
/// <param name="logoStoreService">The store that knows which paths are custom logos.</param>
/// <param name="settings">The application settings, which say how a cached logo is exported.</param>
internal sealed class PlaylistService(
	IServiceScopeFactory serviceScopeFactory,
	IProviderService providerService,
	ISerializerService serializerService,
	ILogoService logoService,
	ILogoStoreService logoStoreService,
	ApplicationSettings settings) : IPlaylistService
{
	public async Task<IPagedList<PlaylistSummaryResponse>> GetPlaylistsAsync(PlaylistSearchQuery? query = null, CancellationToken cancellationToken = default)
	{
		query ??= new PlaylistSearchQuery();

		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		int totalCount = await repositoryService.Playlists
			.CountAsync(cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		IReadOnlyList<PlaylistSummaryResponse> summaries = await repositoryService.Playlists
			.GetListAsync(
				Mappings.PlaylistToSummary,
				new Query<PlaylistEntity> { OrderBy = q => q.OrderBy(p => p.Name), Skip = query.Skip, Take = query.PageSize },
				cancellationToken)
			.ConfigureAwait(false);

		return new PagedList<PlaylistSummaryResponse>(summaries, totalCount, query.PageNumber, query.PageSize);
	}

	public async Task<IPlaylist?> LoadAsync(int id, CancellationToken cancellationToken = default)
	{
		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		PlaylistEntity? entity = await repositoryService.Playlists
			.GetByIdAsync(id, new Query<PlaylistEntity> { Include = [p => p.Entries] }, cancellationToken)
			.ConfigureAwait(false);

		return entity?.ToModel();
	}

	public async Task<int> CreateAsync(string name, IPlaylist playlist, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		PlaylistEntity entity = playlist.ToEntity(name.Trim());

		await repositoryService.Playlists
			.CreateAsync(entity, cancellationToken)
			.ConfigureAwait(false);

		await repositoryService
			.CommitChangesAsync(cancellationToken)
			.ConfigureAwait(false);

		return entity.Id;
	}

	public async Task<bool> UpdateAsync(int id, string name, IPlaylist playlist, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		PlaylistEntity? entity = await repositoryService.Playlists
			.GetByIdAsync(id, new Query<PlaylistEntity> { Include = [p => p.Entries], TrackChanges = true }, cancellationToken)
			.ConfigureAwait(false);

		if (entity is null)
			return false;

		// Header, removed and added entries go into one commit, so a failure leaves the stored playlist untouched.
		entity.Name = name.Trim();
		entity.Apply(playlist);
		repositoryService.PlaylistEntries.Delete(entity.Entries);

		await repositoryService.PlaylistEntries
			.CreateAsync(playlist.ToEntryEntities(id), cancellationToken)
			.ConfigureAwait(false);

		await repositoryService
			.CommitChangesAsync(cancellationToken)
			.ConfigureAwait(false);

		return true;
	}

	public async Task<bool> RenameAsync(int id, string name, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		int updated = await repositoryService.Playlists
			.ExecuteUpdateAsync(id, setters => setters.SetProperty(p => p.Name, name.Trim()), cancellationToken)
			.ConfigureAwait(false);

		return updated > 0;
	}

	public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
	{
		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		// The entries are removed by the cascading foreign key.
		int deleted = await repositoryService.Playlists
			.ExecuteDeleteAsync(id, cancellationToken)
			.ConfigureAwait(false);

		return deleted > 0;
	}

	public async Task<int> ImportAsync(string filePath, string? name = null, CancellationToken cancellationToken = default)
	{
		byte[] fileContent = await providerService.File
			.ReadAllBytesAsync(filePath, cancellationToken)
			.ConfigureAwait(false);

		IPlaylist playlist = serializerService.Deserialize(fileContent);

		return await CreateAsync(name ?? providerService.Path.GetFileNameWithoutExtension(filePath)!, playlist, cancellationToken)
			.ConfigureAwait(false);
	}

	public async Task<bool> ExportAsync(int id, string filePath, CancellationToken cancellationToken = default)
	{
		IPlaylist? playlist = await LoadAsync(id, cancellationToken)
			.ConfigureAwait(false);

		if (playlist is null)
			return false;

		await ApplyCachedLogosAsync(playlist, filePath, cancellationToken)
			.ConfigureAwait(false);

		string fileContent = serializerService.Serialize(playlist);

		await providerService.File
			.WriteAllTextAsync(filePath, fileContent, cancellationToken)
			.ConfigureAwait(false);

		return true;
	}

	public async Task<int> CountRemoteLogosToOfferAsync(int id, CancellationToken cancellationToken = default)
	{
		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		PlaylistEntity? entity = await repositoryService.Playlists
			.GetByIdAsync(id, new Query<PlaylistEntity> { Include = [p => p.Entries] }, cancellationToken)
			.ConfigureAwait(false);

		return entity is null || entity.RemoteLogosDeclined
			? 0
			: entity.Entries.Count(entry => entry.TvgLogo.IsRemoteUrl());
	}

	public async Task DeclineRemoteLogosAsync(int id, CancellationToken cancellationToken = default)
	{
		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		_ = await repositoryService.Playlists
			.ExecuteUpdateAsync(id, setters => setters.SetProperty(p => p.RemoteLogosDeclined, true), cancellationToken)
			.ConfigureAwait(false);
	}

	public async Task<(int Stored, int Total)> StoreRemoteLogosAsync(int id, CancellationToken cancellationToken = default)
	{
		using IServiceScope scope = serviceScopeFactory.CreateScope();
		IRepositoryService repositoryService = GetRepositoryService(scope);

		PlaylistEntity? entity = await repositoryService.Playlists
			.GetByIdAsync(id, new Query<PlaylistEntity> { Include = [p => p.Entries], TrackChanges = true }, cancellationToken)
			.ConfigureAwait(false);

		if (entity is null)
			return (0, 0);

		List<IGrouping<string, PlaylistEntryEntity>> logos = [.. entity.Entries
			.Where(entry => entry.TvgLogo.IsRemoteUrl())
			.GroupBy(entry => entry.TvgLogo!, StringComparer.Ordinal)];

		int stored = 0;

		// The logos of a batch are downloaded at once, the entries are written on this thread afterwards.
		foreach (IGrouping<string, PlaylistEntryEntity>[] batch in logos.Chunk(settings.Logo.MaxParallelDownloads))
		{
			string?[] paths = await Task
				.WhenAll(batch.Select(logo => logoService.StoreCustomLogoAsync(
					logo.Key,
					logo.Select(entry => entry.TvgId).FirstOrDefault(tvgId => !string.IsNullOrWhiteSpace(tvgId)),
					cancellationToken)))
				.ConfigureAwait(false);

			for (int index = 0; index < batch.Length; index++)
			{
				if (paths[index] is not { } path)
					continue;

				foreach (PlaylistEntryEntity entry in batch[index])
					entry.TvgLogo = path;

				stored++;
			}
		}

		if (stored > 0)
		{
			_ = await repositoryService
				.CommitChangesAsync(CancellationToken.None)
				.ConfigureAwait(false);
		}

		return (stored, logos.Count);
	}

	/// <summary>
	/// Points the <c>tvg-logo</c> of every entry whose logo is cached at the cached file.
	/// </summary>
	/// <remarks>
	/// The playlist is the copy that was loaded for the export, the stored one keeps its URLs. A
	/// custom logo is already a local path, it is only written in the configured path style.
	/// </remarks>
	/// <param name="playlist">The playlist that is about to be written.</param>
	/// <param name="filePath">The file the playlist is written to, a relative path starts there.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	private async Task ApplyCachedLogosAsync(IPlaylist playlist, string filePath, CancellationToken cancellationToken)
	{
		if (!settings.Logo.UseLocalPathsOnExport)
			return;

		IReadOnlyDictionary<string, string> pathsByUrl = await logoService
			.GetPathsByUrlAsync(cancellationToken)
			.ConfigureAwait(false);

		string? directory = providerService.Path.GetDirectoryName(providerService.Path.GetFullPath(filePath));

		foreach (EntryModel entry in playlist.Entries)
		{
			if (entry.Metadata.TvgLogo is not { } logo)
				continue;

			string? localPath = pathsByUrl.TryGetValue(logo, out string? cachedPath)
				? cachedPath
				: logoStoreService.IsCustom(logo) ? logo : null;

			if (localPath is null)
				continue;

			entry.Metadata.TvgLogo = settings.Logo.ExportPathStyle is LogoPathStyle.Relative && directory is not null
				? providerService.Path.GetRelativePath(directory, localPath)
				: localPath;
		}
	}

	private static IRepositoryService GetRepositoryService(IServiceScope scope)
		=> scope.ServiceProvider.GetRequiredService<IRepositoryService>();
}