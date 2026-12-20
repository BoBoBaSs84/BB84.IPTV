// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Persistence;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Persistence.Repositories.Base;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;
using BB84.IPTV.M3U.Editor.Domain.Entities;
using BB84.IPTV.M3U.Editor.Infrastructure.Persistence.Repositories.Base;

using Microsoft.EntityFrameworkCore;

namespace BB84.IPTV.M3U.Editor.Infrastructure.Services;

/// <summary>
/// Represents a service that provides access to various repositories.
/// </summary>
/// <param name="context">The database context used for repository operations.</param>
internal sealed class RepositoryService(IDatabaseContext context) : IRepositoryService
{
	private const string CountUserTablesSql =
		"SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT IN ('__EFMigrationsHistory', '__EFMigrationsLock')";

	public IRepositoryBase<CatalogSyncEntity> CatalogSyncs => field ??= new RepositoryBase<CatalogSyncEntity>(context);
	public IRepositoryBase<CategoryEntity> Categories => field ??= new RepositoryBase<CategoryEntity>(context);
	public IRepositoryBase<ChannelEntity> Channels => field ??= new RepositoryBase<ChannelEntity>(context);
	public IRepositoryBase<CountryEntity> Countries => field ??= new RepositoryBase<CountryEntity>(context);
	public IRepositoryBase<CustomChannelEntity> CustomChannels => field ??= new RepositoryBase<CustomChannelEntity>(context);
	public IRepositoryBase<FeedEntity> Feeds => field ??= new RepositoryBase<FeedEntity>(context);
	public IRepositoryBase<GuideEntity> Guides => field ??= new RepositoryBase<GuideEntity>(context);
	public IRepositoryBase<GuideMappingEntity> GuideMappings => field ??= new RepositoryBase<GuideMappingEntity>(context);
	public IRepositoryBase<LanguageEntity> Languages => field ??= new RepositoryBase<LanguageEntity>(context);
	public IRepositoryBase<LogoEntity> Logos => field ??= new RepositoryBase<LogoEntity>(context);
	public IRepositoryBase<PlaylistEntity> Playlists => field ??= new RepositoryBase<PlaylistEntity>(context);
	public IRepositoryBase<PlaylistEntryEntity> PlaylistEntries => field ??= new RepositoryBase<PlaylistEntryEntity>(context);
	public IRepositoryBase<StreamEntity> Streams => field ??= new RepositoryBase<StreamEntity>(context);

	public async Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
		=> await context.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false);

	public async Task<int> CommitChangesAsync(CancellationToken token = default)
		=> await context.SaveChangesAsync(token).ConfigureAwait(false);

	public async Task MigrateDatabaseAsync(CancellationToken cancellationToken = default)
	{
		if (await IsDatabaseWithoutMigrationsAsync(cancellationToken).ConfigureAwait(false))
		{
			await context.Database
				.EnsureDeletedAsync(cancellationToken)
				.ConfigureAwait(false);
		}

		await context.Database
			.MigrateAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	// The repositories delete in bulk, the context itself only saves, connects and migrates.
	public async Task<int> ResetCatalogAsync(CancellationToken cancellationToken = default)
	{
		int deleted = 0;
		deleted += await Streams.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Logos.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Guides.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Feeds.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Channels.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Languages.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Countries.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);
		deleted += await Categories.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);

		// What was synchronized is gone with the catalog, so the next run starts as a first import.
		_ = await CatalogSyncs.ExecuteDeleteAsync(_ => true, cancellationToken).ConfigureAwait(false);

		return deleted;
	}

	/// <summary>
	/// Detects a database created with <c>EnsureCreated</c> before migrations were introduced:
	/// it has tables, but no migration history.
	/// </summary>
	private async Task<bool> IsDatabaseWithoutMigrationsAsync(CancellationToken cancellationToken)
	{
		IEnumerable<string> appliedMigrations = await context.Database
			.GetAppliedMigrationsAsync(cancellationToken)
			.ConfigureAwait(false);

		if (appliedMigrations.Any())
			return false;

		int tableCount = await context.Database
			.SqlQueryRaw<int>(CountUserTablesSql)
			.SingleAsync(cancellationToken)
			.ConfigureAwait(false);

		return tableCount > 0;
	}
}