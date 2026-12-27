// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using BB84.IPTV.M3U.Editor.Application.Properties;
using BB84.IPTV.M3U.Editor.Application.ViewModels.Base;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;
using BB84.SourceGenerators.Attributes;

namespace BB84.IPTV.M3U.Editor.Application.ViewModels;

/// <summary>
/// Represents one field of the entries edited together, written to them only once it is changed.
/// </summary>
[GenerateNotifications(fields: false, partialMethods: true)]
public sealed partial class BulkEditFieldViewModel : ViewModelBase
{
	private readonly Func<IEntry, string?> _read;
	private readonly Action<IEntry, string?> _write;
	private bool _loading;

	/// <summary>
	/// Initializes a new instance of the <see cref="BulkEditFieldViewModel"/> class.
	/// </summary>
	/// <param name="read">Reads the field of an entry.</param>
	/// <param name="write">Writes the field of an entry, <see langword="null"/> clears it.</param>
	public BulkEditFieldViewModel(Func<IEntry, string?> read, Action<IEntry, string?> write)
	{
		_read = read;
		_write = write;
	}

	/// <summary>
	/// Gets or sets the value, the one the entries share or empty if they differ.
	/// </summary>
	public partial string? Value { get; set; }

	/// <summary>
	/// Gets the placeholder shown while the entries differ, <see langword="null"/> if they share the value.
	/// </summary>
	public partial string? Placeholder { get; private set; }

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
		List<string?> values = entries
			.Select(entry => _read(entry) is { Length: > 0 } value ? value : null)
			.Distinct(StringComparer.Ordinal)
			.Take(2)
			.ToList();

		_loading = true;

		try
		{
			Value = values.Count == 1 ? values[0] : null;
			Placeholder = values.Count > 1 ? Resources.MultipleValues : null;
			IsTouched = false;
		}
		finally
		{
			_loading = false;
		}
	}

	/// <summary>
	/// Writes the value to the entries if it was changed, an empty value clears the field.
	/// </summary>
	/// <param name="entries">The entries edited together.</param>
	public void Apply(IEnumerable<IEntry> entries)
	{
		if (!IsTouched)
			return;

		string? value = string.IsNullOrEmpty(Value) ? null : Value;
		foreach (IEntry entry in entries)
			_write(entry, value);
	}

	partial void OnValueChanged(string? value)
	{
		if (!_loading)
			IsTouched = true;
	}
}
