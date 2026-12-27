// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Application.Services;
using BB84.IPTV.M3U.Editor.Domain.Models;

namespace BB84.IPTV.M3U.Editor.Application.Tests.Services;

[TestClass]
public sealed class ChannelsXmlSerializerTests
{
	private readonly ChannelsXmlSerializer _sut = new();

	[TestMethod]
	public void ShouldWriteTheFormatOfTheEpgGrabber()
	{
		string xml = _sut.Serialize([CreateMapping()]);

		Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", xml);
		Assert.Contains("<channels>", xml);
		Assert.Contains("<channel site=\"example.com\" site_id=\"123\" lang=\"de\" xmltv_id=\"DasErste.de\">Das Erste</channel>", xml);
		Assert.Contains("</channels>", xml);
	}

	[TestMethod]
	public void ShouldWriteAnEmptyRootWithoutMappings()
	{
		string xml = _sut.Serialize([]);

		Assert.Contains("<channels />", xml);
	}

	[TestMethod]
	public void ShouldLeaveOutAMappingThatCannotBeGrabbed()
	{
		string xml = _sut.Serialize(
		[
			CreateMapping(),
			CreateMapping(site: null, title: "No site"),
			CreateMapping(siteId: null, title: "No site id"),
			CreateMapping(xmltvId: null, title: "No xmltv id")
		]);

		Assert.Contains("Das Erste", xml);
		Assert.DoesNotContain("No site", xml);
		Assert.DoesNotContain("No site id", xml);
		Assert.DoesNotContain("No xmltv id", xml);
	}

	[TestMethod]
	public void ShouldEscapeWhatXmlCannotHold()
	{
		string xml = _sut.Serialize([CreateMapping(displayName: "Rock & Pop <HD>", siteId: "a\"b")]);

		Assert.Contains("Rock &amp; Pop &lt;HD&gt;", xml);
		Assert.Contains("site_id=\"a&quot;b\"", xml);
		Assert.DoesNotContain("<HD>", xml);
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public void ShouldWriteTheTitleWhenNoNameIsGiven(string? displayName)
	{
		string xml = _sut.Serialize([CreateMapping(displayName: displayName, title: "From the title")]);

		Assert.Contains(">From the title</channel>", xml);
	}

	[TestMethod]
	public void ShouldLeaveOutTheLanguageWhenItIsNotKnown()
	{
		string xml = _sut.Serialize([CreateMapping(lang: null)]);

		Assert.DoesNotContain("lang=", xml);
		Assert.Contains("site=\"example.com\"", xml);
	}

	[TestMethod]
	public void ShouldTrimTheValues()
	{
		string xml = _sut.Serialize([CreateMapping(site: "  example.com  ", siteId: " 123 ", xmltvId: " DasErste.de ")]);

		Assert.Contains("site=\"example.com\"", xml);
		Assert.Contains("site_id=\"123\"", xml);
		Assert.Contains("xmltv_id=\"DasErste.de\"", xml);
	}

	[TestMethod]
	public void ShouldThrowWithoutMappings()
		=> _ = Assert.ThrowsExactly<ArgumentNullException>(() => _sut.Serialize(null!));

	[TestMethod]
	public void DeserializeShouldReadTheChannelsInTheOrderOfTheFile()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<channels>
			  <channel site="magentatv.de" lang="de" xmltv_id="DasErste.de@HD" site_id="12345">Das Erste HD</channel>
			  <channel site="example.com" site_id="7" xmltv_id="ZDF.de">ZDF</channel>
			</channels>
			""";

		IReadOnlyList<Channel> channels = _sut.Deserialize(xml);

		Assert.HasCount(2, channels);
		Assert.AreEqual("magentatv.de", channels[0].Site);
		Assert.AreEqual("12345", channels[0].SiteId);
		Assert.AreEqual("de", channels[0].Lang);
		Assert.AreEqual("DasErste.de@HD", channels[0].XmltvId);
		Assert.AreEqual("Das Erste HD", channels[0].Value);
		Assert.IsNull(channels[1].Lang, "The language is optional.");
	}

	[TestMethod]
	public void DeserializeShouldReadWhatSerializeWrote()
	{
		IReadOnlyList<Channel> channels = _sut.Deserialize(_sut.Serialize([CreateMapping(displayName: "Rock & Pop <HD>")]));

		Channel channel = Assert.ContainsSingle(channels);
		Assert.AreEqual("example.com", channel.Site);
		Assert.AreEqual("123", channel.SiteId);
		Assert.AreEqual("de", channel.Lang);
		Assert.AreEqual("DasErste.de", channel.XmltvId);
		Assert.AreEqual("Rock & Pop <HD>", channel.Value);
	}

	[TestMethod]
	public void DeserializeShouldReadAnEmptyRoot()
		=> Assert.IsEmpty(_sut.Deserialize("<channels />"));

	[TestMethod]
	[DataRow("not xml at all")]
	[DataRow("<channels><channel site=\"a\">")]
	[DataRow("<tv><channel id=\"a\" /></tv>")]
	public void DeserializeShouldRejectWhatIsNotAChannelsFile(string content)
		=> _ = Assert.ThrowsExactly<InvalidDataException>(() => _sut.Deserialize(content));

	[TestMethod]
	public void DeserializeShouldRejectADocumentTypeDefinition()
	{
		const string xml = """
			<?xml version="1.0"?>
			<!DOCTYPE channels [<!ENTITY name "Das Erste">]>
			<channels><channel site="a" site_id="1" xmltv_id="b">&name;</channel></channels>
			""";

		_ = Assert.ThrowsExactly<InvalidDataException>(() => _sut.Deserialize(xml));
	}

	private static GuideMappingResponse CreateMapping(
		string? site = "example.com",
		string? siteId = "123",
		string? lang = "de",
		string? xmltvId = "DasErste.de",
		string? displayName = "Das Erste",
		string title = "Das Erste") => new()
		{
			EntryKey = xmltvId ?? title,
			Title = title,
			Site = site,
			SiteId = siteId,
			Lang = lang,
			XmltvId = xmltvId,
			DisplayName = displayName
		};
}
