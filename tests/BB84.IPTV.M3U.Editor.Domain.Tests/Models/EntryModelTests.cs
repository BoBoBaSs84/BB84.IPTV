// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using System.ComponentModel;

using BB84.IPTV.M3U.Editor.Domain.Models;

namespace BB84.IPTV.M3U.Editor.Domain.Tests.Models;

[TestClass]
public sealed class EntryModelTests
{
	[TestMethod]
	public void EmptyFilePathShouldReportErrorAndRaiseErrorsChanged()
	{
		EntryModel entry = new("Title", "http://example.com/stream");
		List<string?> changed = [];
		entry.ErrorsChanged += (s, e) => changed.Add(e.PropertyName);

		entry.FilePath = string.Empty;

		Assert.IsTrue(entry.HasErrors);
		Assert.AreEqual(1, entry.GetErrors(nameof(EntryModel.FilePath)).Cast<string>().Count());
		CollectionAssert.AreEqual(new[] { nameof(EntryModel.FilePath) }, changed);
	}

	[TestMethod]
	public void ValidFilePathShouldReportNoErrors()
	{
		EntryModel entry = new("Title", "http://example.com/stream");

		Assert.IsFalse(entry.HasErrors);
		Assert.IsFalse(entry.GetErrors(nameof(EntryModel.FilePath)).Cast<string>().Any());
		Assert.IsFalse(entry.GetErrors(null).Cast<string>().Any());
	}

	[TestMethod]
	public void SettingFilePathShouldRaisePropertyChanged()
	{
		EntryModel entry = new("Title", "http://example.com/stream");
		List<string?> changed = [];
		((INotifyPropertyChanged)entry).PropertyChanged += (s, e) => changed.Add(e.PropertyName);

		entry.FilePath = "http://example.com/other";

		CollectionAssert.AreEqual(new[] { nameof(EntryModel.FilePath) }, changed);
	}
}
