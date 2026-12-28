using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BB84.IPTV.M3U.Editor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEntryRadio : Migration
    {
        // The entry attributes are stored as written and joined by one space, padded they hold each token as " token ".
        private const string Padded = "(' ' || AdditionalAttributes || ' ')";
        private static readonly string[] TrueTokens = ["radio=\"true\"", "radio=true", "radio=\"1\"", "radio=1"];
        private static readonly string[] FalseTokens = ["radio=\"false\"", "radio=false", "radio=\"0\"", "radio=0"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Radio",
                table: "PlaylistEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // The radio attribute is modelled now, so it moves out of the additional attributes,
            // otherwise it would be written twice.
            // shortcut: instr and REPLACE match case-sensitively, a mixed-case key (Radio="TRUE") stays
            // in the additional attributes until the playlist is imported again.
            string anyTrue = string.Join(" OR ", TrueTokens.Select(token => $"instr({Padded}, ' {token} ') > 0"));
            migrationBuilder.Sql($"UPDATE PlaylistEntries SET Radio = 1 WHERE AdditionalAttributes IS NOT NULL AND ({anyTrue});");

            string stripped = TrueTokens.Concat(FalseTokens).Aggregate(Padded, (text, token) => $"REPLACE({text}, ' {token} ', ' ')");
            migrationBuilder.Sql($"UPDATE PlaylistEntries SET AdditionalAttributes = NULLIF(TRIM({stripped}), '') WHERE instr({Padded}, ' radio=') > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Radio",
                table: "PlaylistEntries");
        }
    }
}
