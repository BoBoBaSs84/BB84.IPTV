// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.Services;
using BB84.IPTV.M3U.Editor.Application.Abstractions.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.Services;

/// <summary>
/// The navigation service class.
/// </summary>
/// <param name="viewModelFactory">The function for creating a specific view model.</param>
[GenerateNotifications(fields: false)]
internal sealed partial class NavigationService(Func<Type, ViewModelBase> viewModelFactory) : INavigationService
{

	public partial ViewModelBase CurrentView { get; private set; }

	public void NavigateTo<T>() where T : ViewModelBase, INavigateable
		=> CurrentView = viewModelFactory.Invoke(typeof(T));
}
