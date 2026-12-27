// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Contracts.Responses;
using BB84.IPTV.M3U.Editor.Domain.Models;

namespace BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;

/// <summary>
/// Represents the serializer that writes and reads the <c>channels.xml</c> of the iptv-org EPG grabber.
/// </summary>
public interface IChannelsXmlSerializer
{
	/// <summary>
	/// Writes the mappings as a <c>channels.xml</c>.
	/// </summary>
	/// <param name="mappings">The mappings to write, an incomplete one is left out.</param>
	/// <returns>The content of the file.</returns>
	string Serialize(IEnumerable<GuideMappingResponse> mappings);

	/// <summary>
	/// Reads the channels of a <c>channels.xml</c>, in the order of the file.
	/// </summary>
	/// <param name="content">The content of the file.</param>
	/// <returns>The channels of the file.</returns>
	/// <exception cref="InvalidDataException">Thrown if the content is not a valid <c>channels.xml</c>.</exception>
	IReadOnlyList<Channel> Deserialize(string content);
}