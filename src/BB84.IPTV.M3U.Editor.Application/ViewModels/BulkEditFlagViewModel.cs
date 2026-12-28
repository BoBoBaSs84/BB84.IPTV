// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents one flag of the entries edited together, written to them only once it is set.
/// </summary>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class BulkEditFlagViewModel : ViewModelBase
{
	private readonly Func<IEntry, bool> _read;
	private readonly Action<IEntry, bool> _write;
	private bool _loading;

	/// <summary>
	/// Initializes a new instance of the <see cref="BulkEditFlagViewModel"/> class.
	/// </summary>
	/// <param name="read">Reads the flag of an entry.</param>
	/// <param name="write">Writes the flag of an entry.</param>
	public BulkEditFlagViewModel(Func<IEntry, bool> read, Action<IEntry, bool> write)
	{
		_read = read;
		_write = write;
	}

	/// <summary>
	/// Gets or sets the value, the one the entries share or <see langword="null"/> if they differ.
	/// </summary>
	public partial bool? Value { get; set; }

	/// <summary>
	/// Indicates whether the value was changed since the entries were loaded.
	/// </summary>
	public bool IsTouched { get; private set; }

	/// <summary>
	/// Shows the value of the entries, untouched.
	/// </summary>
	/// <param name="entries">The entries edited together.</param>
	public void Load(IEnumerable<IEntry> entries)
	{
		List<bool> values = [.. entries.Select(_read).Distinct().Take(2)];

		_loading = true;

		try
		{
			Value = values.Count == 1 ? values[0] : null;
			IsTouched = false;
		}
		finally
		{
			_loading = false;
		}
	}

	/// <summary>
	/// Writes the value to the entries if it was changed, the undetermined value leaves them as they are.
	/// </summary>
	/// <param name="entries">The entries edited together.</param>
	public void Apply(IEnumerable<IEntry> entries)
	{
		if (!IsTouched || Value is not bool value)
			return;

		foreach (IEntry entry in entries)
			_write(entry, value);
	}

	partial void OnValueChanged(bool? value)
	{
		if (!_loading)
			IsTouched = true;
	}
}
