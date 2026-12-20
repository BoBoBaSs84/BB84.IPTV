// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Persistence.Repositories.Base;
using BB84.IPTV.M3U.Editor.Domain.Entities;

namespace BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Services;

/// <summary>
/// Represents a service interface that provides access to various repositories.
/// </summary>
public interface IRepositoryService
{
	/// <summary>
	/// The repository instance for what is known about the catalog synchronization.
	/// </summary>
	IRepositoryBase<CatalogSyncEntity> CatalogSyncs { get; }

	/// <summary>
	/// The repository instance for managing categories.
	/// </summary>
	IRepositoryBase<CategoryEntity> Categories { get; }

	/// <summary>
	/// The repository instance for managing channels.
	/// </summary>
	IRepositoryBase<ChannelEntity> Channels { get; }

	/// <summary>
	/// The repository instance for managing countries.
	/// </summary>
	IRepositoryBase<CountryEntity> Countries { get; }

	/// <summary>
	/// The repository instance for managing user defined channels.
	/// </summary>
	IRepositoryBase<CustomChannelEntity> CustomChannels { get; }

	/// <summary>
	/// The repository instance for managing feeds.
	/// </summary>
	IRepositoryBase<FeedEntity> Feeds { get; }

	/// <summary>
	/// The repository instance for managing guides.
	/// </summary>
	IRepositoryBase<GuideEntity> Guides { get; }

	/// <summary>
	/// The repository instance for managing the guide mappings of the playlists.
	/// </summary>
	IRepositoryBase<GuideMappingEntity> GuideMappings { get; }

	/// <summary>
	/// The repository instance for managing languages.
	/// </summary>
	IRepositoryBase<LanguageEntity> Languages { get; }

	/// <summary>
	/// The repository instance for managing logos.
	/// </summary>
	IRepositoryBase<LogoEntity> Logos { get; }

	/// <summary>
	/// The repository instance for managing playlists.
	/// </summary>
	IRepositoryBase<PlaylistEntity> Playlists { get; }

	/// <summary>
	/// The repository instance for managing playlist entries.
	/// </summary>
	IRepositoryBase<PlaylistEntryEntity> PlaylistEntries { get; }

	/// <summary>
	/// The repository instance for managing streams.
	/// </summary>
	IRepositoryBase<StreamEntity> Streams { get; }

	/// <summary>
	/// Indicates whether the service can establish a connection to the database, ensuring that it is accessible and
	/// operational for performing data operations.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token that can be used to cancel the operation if needed.</param>
	/// <returns>A boolean value indicating whether the service can successfully connect to the database.</returns>
	Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Should commit all the changes to the database context async.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token that can be used to cancel the operation if needed.</param>
	/// <returns>From the commit affected changes.</returns>
	Task<int> CommitChangesAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates the database or brings its schema up to date by applying the pending migrations.
	/// </summary>
	/// <remarks>
	/// A database created before migrations were introduced only holds catalog data, which can be imported
	/// again, so it is deleted and created anew.
	/// </remarks>
	/// <param name="cancellationToken">The cancellation token that can be used to cancel the operation if needed.</param>
	/// <returns>A task that represents the asynchronous operation.</returns>
	Task MigrateDatabaseAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes all catalog data imported from iptv-org (categories, countries, languages, channels, feeds,
	/// guides, logos and streams), so it can be imported again. Playlists are kept.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token that can be used to cancel the operation if needed.</param>
	/// <returns>The number of deleted rows.</returns>
	Task<int> ResetCatalogAsync(CancellationToken cancellationToken = default);
}
