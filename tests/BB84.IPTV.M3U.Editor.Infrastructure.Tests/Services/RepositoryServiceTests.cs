// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Infrastructure.Persistence;
using BB84.IPTV.M3U.Editor.Infrastructure.Persistence;
using BB84.IPTV.M3U.Editor.Infrastructure.Tests.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BB84.IPTV.M3U.Editor.Infrastructure.Tests.Services;

[TestClass]
public sealed class RepositoryServiceTests
{
	private const string CountHistory = "SELECT COUNT(*) FROM __EFMigrationsHistory";
	private const string CountPlaylistTables = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Playlists', 'PlaylistEntries')";

	[TestMethod]
	public async Task MigrateDatabaseAsyncShouldCreateTheSchema()
	{
		using SqliteTestDatabase database = SqliteTestDatabase.InFile();

		await database.WithRepositoryAsync(r => r.MigrateDatabaseAsync(TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreEqual(2, database.Scalar(CountPlaylistTables));
		Assert.IsGreaterThan(0L, database.Scalar(CountHistory));
	}

	[TestMethod]
	public async Task MigrateDatabaseAsyncShouldKeepDataOfAMigratedDatabase()
	{
		using SqliteTestDatabase database = SqliteTestDatabase.InFile();
		await database.WithRepositoryAsync(r => r.MigrateDatabaseAsync(TestContext.CancellationToken)).ConfigureAwait(false);
		database.Execute("INSERT INTO Playlists (Name, Cache, Deinterlace, Refresh) VALUES ('Mine', 0, 0, 0)");

		await database.WithRepositoryAsync(r => r.MigrateDatabaseAsync(TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreEqual(1, database.Scalar("SELECT COUNT(*) FROM Playlists"));
	}

	[TestMethod]
	public async Task MigrateDatabaseAsyncShouldRecreateADatabaseWithoutMigrationHistory()
	{
		using SqliteTestDatabase database = SqliteTestDatabase.InFile();
		// A catalog-only database as created by EnsureCreated before migrations were introduced.
		database.Execute("CREATE TABLE Channels (Id INTEGER PRIMARY KEY, Channel TEXT NOT NULL)");
		database.Execute("INSERT INTO Channels (Channel) VALUES ('DasErste.de')");

		await database.WithRepositoryAsync(r => r.MigrateDatabaseAsync(TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreEqual(2, database.Scalar(CountPlaylistTables));
		Assert.AreEqual(0, database.Scalar("SELECT COUNT(*) FROM Channels"));
		Assert.IsGreaterThan(0L, database.Scalar(CountHistory));
	}

	[TestMethod]
	public async Task MigrateDatabaseAsyncShouldMoveTheRadioAttributeOfStoredEntriesIntoItsColumn()
	{
		using SqliteTestDatabase database = SqliteTestDatabase.InFile();
		using (IServiceScope scope = database.Services.CreateScope())
		{
			DatabaseContext context = (DatabaseContext)scope.ServiceProvider.GetRequiredService<IDatabaseContext>();
			await context.Database.MigrateAsync("AddRemoteLogosDeclined", TestContext.CancellationToken).ConfigureAwait(false);
		}

		database.Execute("INSERT INTO Playlists (Id, Name, Cache, Deinterlace, Refresh) VALUES (1, 'Mine', 0, 0, 0)");
		database.Execute("""
			INSERT INTO PlaylistEntries (Id, PlaylistId, Position, Duration, Title, Url, Censored, AdditionalAttributes) VALUES
			(1, 1, 0, -1, 'A', 'http://a', 0, 'tvg-country="DE" radio="true" catchup="append"'),
			(2, 1, 1, -1, 'B', 'http://b', 0, 'radio="false"'),
			(3, 1, 2, -1, 'C', 'http://c', 0, 'radio=1'),
			(4, 1, 3, -1, 'D', 'http://d', 0, NULL)
			""");

		await database.WithRepositoryAsync(r => r.MigrateDatabaseAsync(TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreEqual(1, database.Scalar("SELECT COUNT(*) FROM PlaylistEntries WHERE Id = 1 AND Radio = 1 AND AdditionalAttributes = 'tvg-country=\"DE\" catchup=\"append\"'"));
		Assert.AreEqual(1, database.Scalar("SELECT COUNT(*) FROM PlaylistEntries WHERE Id = 2 AND Radio = 0 AND AdditionalAttributes IS NULL"));
		Assert.AreEqual(1, database.Scalar("SELECT COUNT(*) FROM PlaylistEntries WHERE Id = 3 AND Radio = 1 AND AdditionalAttributes IS NULL"));
		Assert.AreEqual(1, database.Scalar("SELECT COUNT(*) FROM PlaylistEntries WHERE Id = 4 AND Radio = 0 AND AdditionalAttributes IS NULL"));
	}

	public TestContext TestContext { get; set; }
}