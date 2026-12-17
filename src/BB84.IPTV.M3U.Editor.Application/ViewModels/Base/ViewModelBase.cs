// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels.Base;

/// <summary>
/// The base class for all view models.
/// </summary>
[GenerateNotifications(fields: false)]
public abstract partial class ViewModelBase
{
	private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;

	/// <summary>
	/// Runs the action on the thread the view model was created on, the one the user interface
	/// belongs to.
	/// </summary>
	/// <remarks>
	/// A subscription of the event service and the error callback of an asynchronous command both
	/// run on a thread pool thread. A property a control is bound to must not be set there: the
	/// control verifies the thread while it handles the change and throws, which ends the
	/// application.
	/// </remarks>
	/// <param name="action">The action to run.</param>
	/// <exception cref="ArgumentNullException">Thrown when the action is <see langword="null"/>.</exception>
	protected void Invoke(Action action)
	{
		ArgumentNullException.ThrowIfNull(action);

		if (_synchronizationContext is null || _synchronizationContext == SynchronizationContext.Current)
			action();
		else
			_synchronizationContext.Post(_ => action(), null);
	}
}
