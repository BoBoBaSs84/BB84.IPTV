// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.Globalization;
using System.Text;

using BB84.IPTV.M3U.Editor.Application.Services;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.IPTV.M3U.Editor.Domain.Enumerators;
using BB84.IPTV.M3U.Editor.Domain.Models;

namespace BB84.IPTV.M3U.Editor.Application.Tests.Services;

[TestClass]
public sealed class SerializerServiceTests
{
	private readonly SerializerService _sut;

	public SerializerServiceTests()
		=> _sut = new(new ProviderService());

	[TestMethod]
	public void DeserializeShouldThrowInvalidDataExceptionWhenFileIsNotValidM3U()
	{
		string[] invalidFileLines = ["#EXTINF:123, Sample artist - Sample title", "http://example.com/stream"];

		Assert.Throws<InvalidDataException>(() => _sut.Deserialize(invalidFileLines));
	}

	[TestMethod]
	public void DeserializeShouldParseHeaderAttributesAndEntries()
	{
		string[] fileLines =
		[
			"#EXTM3U url-tvg=\"https://tvg.example\" refresh=\"60\" cache=\"120\"",
			"#EXTINF:123 censored=\"1\" tvg-id=\"id1\" tvg-name=\"name1\" tvg-logo=\"logo1\" group_id=\"group1\" group-title=\"News\",Channel 1",
			"#EXTGRP:Favorites",
			"https://example.com/stream1"
		];

		var result = _sut.Deserialize(fileLines);

		Assert.AreEqual("https://tvg.example", result.UrlTvg);
		Assert.AreEqual(60, result.Refresh);
		Assert.AreEqual(120, result.Cache);

		EntryModel entry = result.Entries.Single();
		Assert.AreEqual(123, entry.Duration);
		Assert.AreEqual("Channel 1", entry.Title);
		Assert.AreEqual("Favorites", entry.Grouping);
		Assert.AreEqual("https://example.com/stream1", entry.FilePath);
		Assert.IsTrue(entry.Metadata.Censored);
		Assert.AreEqual("id1", entry.Metadata.TvgId);
		Assert.AreEqual("name1", entry.Metadata.TvgName);
		Assert.AreEqual("logo1", entry.Metadata.TvgLogo);
		Assert.AreEqual("group1", entry.Metadata.GroupId);
		Assert.AreEqual("News", entry.Metadata.GroupTitle);
	}

	[TestMethod]
	[DataRow("radio=\"true\"", true)]
	[DataRow("radio=\"TRUE\"", true)]
	[DataRow("radio=1", true)]
	[DataRow("radio=\"false\"", false)]
	[DataRow("radio=\"0\"", false)]
	public void DeserializeShouldReadTheRadioAttributeAsAFlag(string attribute, bool expected)
	{
		string[] fileLines =
		[
			"#EXTM3U",
			$"#EXTINF:-1 tvg-name=\"100'5 Alemannia\" group-title=\"Radio-DE\" {attribute} tvg-country=\"DE\",100'5 Alemannia",
			"https://stream.dashitradio.de/alemannia/mp3-128/stream.mp3"
		];

		EntryModel entry = _sut.Deserialize(fileLines).Entries.Single();

		Assert.AreEqual(expected, entry.Metadata.Radio);
		Assert.AreEqual("tvg-country=\"DE\"", entry.Metadata.AdditionalAttributes, "The modelled attribute is not kept as an additional one.");
	}

	[TestMethod]
	public void SerializeShouldWriteTheRadioAttributeOnlyWhenSet()
	{
		EntryModel radio = new("Radio", "https://example.com/radio", metadata: new MetadataModel { Radio = true });
		EntryModel tv = new("TV", "https://example.com/tv");

		string result = _sut.Serialize(new PlaylistModel(new PlaylistModel(), [radio, tv]));

		Assert.Contains("#EXTINF:-1 radio=\"true\",Radio", result);
		Assert.Contains("#EXTINF:-1,TV", result);
		Assert.IsTrue(_sut.Deserialize(Encoding.UTF8.GetBytes(result)).Entries.First().Metadata.Radio);
	}

	[TestMethod]
	public void DeserializeShouldIgnoreInvalidHeaderNumbers()
	{
		string[] fileLines =
		[
			"#EXTM3U refresh=\"abc\" cache=\"xyz\"",
			"#EXTINF:10,Channel",
			"https://example.com/stream"
		];

		var result = _sut.Deserialize(fileLines);

		Assert.AreEqual(0, result.Refresh);
		Assert.AreEqual(0, result.Cache);
	}

	[TestMethod]
	public void DeserializeShouldUseEmptyTitleWhenNoCommaIsProvided()
	{
		string[] fileLines =
		[
			"#EXTM3U",
			"#EXTINF:20 tvg-id=\"id1\"",
			"https://example.com/stream"
		];

		var result = _sut.Deserialize(fileLines);

		EntryModel entry = result.Entries.Single();
		Assert.AreEqual(20, entry.Duration);
		Assert.AreEqual(string.Empty, entry.Title);
	}

	[TestMethod]
	public void DeserializeByteArrayShouldParsePlaylist()
	{
		string content = "#EXTM3U\n#EXTINF:5,Title\nhttps://example.com/stream\n";
		byte[] bytes = Encoding.UTF8.GetBytes(content);

		var result = _sut.Deserialize(bytes);

		EntryModel entry = result.Entries.Single();
		Assert.AreEqual("Title", entry.Title);
		Assert.AreEqual("https://example.com/stream", entry.FilePath);
	}

	[TestMethod]
	[DataRow("utf-8-no-bom")]
	[DataRow("utf-8")]
	[DataRow("utf-16")]
	[DataRow("utf-16BE")]
	[DataRow("utf-32")]
	[DataRow("utf-32BE")]
	public void DeserializeByteArrayShouldReadUnicodeFiles(string encoding)
	{
		Encoding marked = encoding is "utf-8-no-bom" ? new UTF8Encoding(false) : Encoding.GetEncoding(encoding);
		byte[] bytes = [.. marked.Preamble, .. marked.GetBytes(Sample)];

		var result = _sut.Deserialize(bytes);

		Assert.AreEqual("Österreich 1 €", result.Entries.Single().Title);
	}

	[TestMethod]
	[DataRow("de-DE", 1252, "Österreich 1 €")]
	[DataRow("cs-CZ", 1250, "ČT1 Šport")]
	[DataRow("ru-RU", 1251, "Первый канал")]
	public void DeserializeByteArrayShouldReadAnAnsiFileInTheCodePageOfTheCulture(string culture, int codePage, string title)
	{
		byte[] bytes = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!
			.GetBytes($"#EXTM3U\n#EXTINF:-1,{title}\nhttp://example.com/1.m3u8\n");
		CultureInfo current = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

			var result = _sut.Deserialize(bytes);

			Assert.AreEqual(title, result.Entries.Single().Title);
		}
		finally
		{
			CultureInfo.CurrentCulture = current;
		}
	}

	private const string Sample = "#EXTM3U\n#EXTINF:-1 tvg-id=\"ORF1.at\",Österreich 1 €\nhttp://example.com/orf1.m3u8\n";

	[TestMethod]
	public void DeserializeFilePathShouldParsePlaylist()
	{
		string filePath = Path.GetTempFileName();
		try
		{
			File.WriteAllText(filePath, "#EXTM3U\r\n#EXTINF:1,Title\r\nhttps://example.com/stream\r\n");

			var result = _sut.Deserialize(filePath);

			Assert.HasCount(1, result.Entries);
		}
		finally
		{
			if (File.Exists(filePath))
				File.Delete(filePath);
		}
	}

	[TestMethod]
	public void SerializeShouldIncludePlaylistAndEntryAttributes()
	{
		PlaylistModel playlist = new()
		{
			UrlTvg = "https://tvg.example",
			Cache = 120,
			Deinterlace = Deinterlace.Blend,
			Refresh = 60
		};

		MetadataModel metadata = new()
		{
			Censored = true,
			Radio = true,
			TvgId = "id1",
			TvgName = "name1",
			TvgLogo = "logo1",
			GroupId = "group1",
			GroupTitle = "News"
		};

		EntryModel entry = new("Channel 1", "https://example.com/stream", 123, "Favorites", metadata);
		PlaylistModel fullPlaylist = new(playlist, [entry]);

		string result = _sut.Serialize(fullPlaylist);

		Assert.Contains("#EXTM3U", result);
		Assert.Contains("url-tvg=\"https://tvg.example\"", result);
		Assert.Contains("cache=\"120\"", result);
		Assert.Contains("deinterlace=\"1\"", result);
		Assert.Contains("refresh=\"60\"", result);
		Assert.Contains("#EXTINF:123 censored=\"1\" radio=\"true\" tvg-id=\"id1\" tvg-name=\"name1\" tvg-logo=\"logo1\" group_id=\"group1\" group-title=\"News\"", result);
		Assert.Contains(",Channel 1", result);
		Assert.Contains("#EXTGRP:Favorites", result);
		Assert.Contains("https://example.com/stream", result);
	}

	[TestMethod]
	public void SerializeShouldReplaceDoubleQuotesInAttributeValues()
	{
		MetadataModel metadata = new() { TvgName = "Say \"Hi\"", GroupTitle = "19\" TV, News" };
		PlaylistModel playlist = new(new PlaylistModel() { UrlTvg = "https://tvg.example/\"a\"" }, [new EntryModel("Say \"Hi\"", "https://example.com/stream", -1, null, metadata)]);

		IPlaylist result = _sut.Deserialize(Encoding.UTF8.GetBytes(_sut.Serialize(playlist)));

		EntryModel entry = result.Entries.Single();
		Assert.AreEqual("https://tvg.example/'a'", result.UrlTvg);
		Assert.IsNull(result.AdditionalAttributes);
		Assert.AreEqual("Say 'Hi'", entry.Metadata.TvgName);
		Assert.AreEqual("19' TV, News", entry.Metadata.GroupTitle);
		Assert.IsNull(entry.Metadata.AdditionalAttributes);
		Assert.AreEqual("Say \"Hi\"", entry.Title, "The title is not quoted, it keeps its double quotes.");
	}

	[TestMethod]
	public void SerializeShouldWriteEachDirectiveOnItsOwnLine()
	{
		EntryModel entry = new("Channel 1", "https://example.com/stream", -1, "Favorites") { Directives = "#EXTVLCOPT:http-user-agent=Test" };
		PlaylistModel playlist = new(new PlaylistModel(), [entry]);

		string result = _sut.Serialize(playlist);

		Assert.AreEqual(
			"#EXTM3U\n#EXTINF:-1,Channel 1\n#EXTGRP:Favorites\n#EXTVLCOPT:http-user-agent=Test\nhttps://example.com/stream\n",
			result);
	}

	[TestMethod]
	public void DeserializeShouldMatchAttributeKeysExactly()
	{
		string[] fileLines =
		[
			"#EXTM3U",
			"#EXTINF:-1 tvg-name=\"tvg-id is part of the name\" x-tvg-id=\"other\" tvg-id=\"real\",Channel",
			"https://example.com/stream"
		];

		EntryModel entry = _sut.Deserialize(fileLines).Entries.Single();

		Assert.AreEqual("real", entry.Metadata.TvgId);
		Assert.AreEqual("tvg-id is part of the name", entry.Metadata.TvgName);
		Assert.AreEqual("x-tvg-id=\"other\"", entry.Metadata.AdditionalAttributes);
	}

	[TestMethod]
	public void DeserializeShouldKeepCommasInQuotedValuesAndTitle()
	{
		string[] fileLines =
		[
			"#EXTM3U",
			"#EXTINF:-1 group-title=\"News, Sports\",Title, with comma",
			"https://example.com/stream"
		];

		EntryModel entry = _sut.Deserialize(fileLines).Entries.Single();

		Assert.AreEqual("News, Sports", entry.Metadata.GroupTitle);
		Assert.AreEqual("Title, with comma", entry.Title);
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	[DataRow("\r")]
	public void DeserializeByteArrayShouldSplitAllLineEndings(string newLine)
	{
		string content = string.Join(newLine, "#EXTM3U", "#EXTINF:5,First", "https://example.com/1", "#EXTINF:5,Second", "https://example.com/2");

		var result = _sut.Deserialize(Encoding.UTF8.GetBytes(content));

		Assert.AreEqual("First|Second", string.Join('|', result.Entries.Select(e => e.Title)));
	}

	[TestMethod]
	public void DeserializeByteArrayShouldIgnoreByteOrderMark()
	{
		byte[] content = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("#EXTM3U\n#EXTINF:5,Title\nhttps://example.com/stream\n")];

		var result = _sut.Deserialize(content);

		Assert.HasCount(1, result.Entries);
	}

	[TestMethod]
	public void DeserializeShouldKeepUnknownAttributesAndDirectives()
	{
		string[] fileLines =
		[
			"#EXTM3U x-tvg-url=\"https://epg.example\" deinterlace=\"2\"",
			"#EXTINF:-1 tvg-id=\"id1\" tvg-country=\"DE\" user-agent=\"Agent\",Channel",
			"#EXTVLCOPT:http-referrer=https://example.com",
			"https://example.com/stream"
		];

		var result = _sut.Deserialize(fileLines);
		EntryModel entry = result.Entries.Single();

		Assert.AreEqual(Deinterlace.Mean, result.Deinterlace);
		Assert.AreEqual("x-tvg-url=\"https://epg.example\"", result.AdditionalAttributes);
		Assert.AreEqual("tvg-country=\"DE\" user-agent=\"Agent\"", entry.Metadata.AdditionalAttributes);
		Assert.AreEqual("#EXTVLCOPT:http-referrer=https://example.com", entry.Directives);
	}

	[TestMethod]
	public void DeserializeShouldKeepLinksWithoutExtInf()
	{
		string[] fileLines = ["#EXTM3U", "https://example.com/plain", "#EXTINF:-1,Channel", "https://example.com/stream"];

		var result = _sut.Deserialize(fileLines);

		Assert.AreEqual("https://example.com/plain|https://example.com/stream", string.Join('|', result.Entries.Select(e => e.FilePath)));
	}

	[TestMethod]
	public void SerializeShouldRoundTripDeserializedPlaylist()
	{
		string content =
			"#EXTM3U url-tvg=\"https://tvg.example\" cache=\"500\" deinterlace=\"1\" refresh=\"3600\" x-tvg-url=\"https://epg.example\"\n" +
			"#EXTINF:-1 censored=\"1\" tvg-id=\"DasErste.de\" tvg-name=\"Das Erste\" tvg-logo=\"https://logo.example/ard.png\" group_id=\"1\" group-title=\"DE, Public\" tvg-country=\"DE\",Das Erste, HD\n" +
			"#EXTGRP:Favorites\n" +
			"#EXTVLCOPT:http-user-agent=Mozilla/5.0\n" +
			"https://example.com/ard.m3u8\n" +
			"#EXTINF:120,Local camera\n" +
			"rtsp://192.168.12.1:554\n";

		string result = _sut.Serialize(_sut.Deserialize(Encoding.UTF8.GetBytes(content)));

		Assert.AreEqual(content, result);
	}

	[TestMethod]
	public void DeserializeShouldKeepDirectivesThatComeBeforeTheirExtInf()
	{
		string[] fileLines =
		[
			"#EXTM3U",
			"#PLAYLIST:Sport",
			"#EXTVLCOPT:http-user-agent=Foo",
			"#EXTGRP:Favorites",
			"#EXTINF:-1 tvg-id=\"DasErste.de\",Das Erste",
			"http://example.com/daserste.m3u8",
			"#EXTVLCOPT:http-referrer=https://example.com",
			"https://example.com/plain"
		];

		List<EntryModel> entries = [.. _sut.Deserialize(fileLines).Entries];

		Assert.AreEqual("#PLAYLIST:Sport\n#EXTVLCOPT:http-user-agent=Foo", entries[0].Directives);
		Assert.AreEqual("Favorites", entries[0].Grouping);
		Assert.AreEqual("#EXTVLCOPT:http-referrer=https://example.com", entries[1].Directives);
		Assert.IsNull(entries[1].Grouping);
	}

	[TestMethod]
	public void SerializeShouldKeepDirectivesThatComeBeforeTheFirstExtInf()
	{
		string content =
			"#EXTM3U\n" +
			"#PLAYLIST:Sport\n" +
			"#EXTVLCOPT:http-user-agent=Foo\n" +
			"#EXTINF:-1 tvg-id=\"DasErste.de\",Das Erste\n" +
			"http://example.com/daserste.m3u8\n";

		string result = _sut.Serialize(_sut.Deserialize(Encoding.UTF8.GetBytes(content)));

		Assert.Contains("#PLAYLIST:Sport\n", result);
		Assert.Contains("#EXTVLCOPT:http-user-agent=Foo\n", result);
		Assert.AreEqual(result, _sut.Serialize(_sut.Deserialize(Encoding.UTF8.GetBytes(result))), "A second round trip changes nothing.");
	}

	[TestMethod]
	[DataRow("catchup=\"append\" x=\"1\" CATCHUP=\"old\"", "catchup", "default", "catchup=\"default\" x=\"1\"", DisplayName = "Duplicates in any case collapse into one")]
	[DataRow("x=\"1\" catchup=\"append\"", "catchup", null, "x=\"1\"", DisplayName = "Null removes the attribute")]
	[DataRow("x=\"1\"", "tvg-id", "a", "x=\"1\"", DisplayName = "A modelled key is refused")]
	[DataRow("x=\"1\"", "catchup days", "7", "x=\"1\"", DisplayName = "An invalid key is refused")]
	[DataRow(null, "title", "say \"hi\"", "title=\"say 'hi'\"", DisplayName = "Quotes in the value are replaced")]
	public void SetAttributeShouldChangeOnlyTheGivenKey(string? attributes, string key, string? value, string? expected)
		=> Assert.AreEqual(expected, SerializerService.SetAttribute(attributes, key, value));

	[TestMethod]
	public void SerializeShouldOmitOptionalPlaylistAttributesWhenNotSet()
	{
		PlaylistModel playlist = new();
		string result = _sut.Serialize(playlist);

		Assert.Contains("#EXTM3U", result);
		Assert.IsFalse(result.Contains("url-tvg=", StringComparison.Ordinal));
		Assert.IsFalse(result.Contains("cache=", StringComparison.Ordinal));
		Assert.IsFalse(result.Contains("deinterlace=", StringComparison.Ordinal));
		Assert.IsFalse(result.Contains("refresh=", StringComparison.Ordinal));
	}
}
