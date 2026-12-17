// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.Settings.Base;

/// <summary>
/// Represents the base class for application settings, providing common functionality
/// for all settings classes.
/// </summary>
[GenerateNotifications(fields: false)]
public abstract partial class SettingsBase
{ }
