// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using BB84.IPTV.M3U.Editor.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Domain.Abstractions.Models;

namespace BB84.IPTV.M3U.Editor.Controls;

/// <summary>
/// Represents the playlist control in the IPTV M3U Editor application.
/// </summary>
public partial class PlaylistControl : UserControl
{
	private bool _runningAction;

	/// <summary>
	/// Initializes a new instance of the <see cref="PlaylistControl"/> class.
	/// </summary>
	public PlaylistControl()
		=> InitializeComponent();

	private PlaylistViewModel? ViewModel
		=> DataContext as PlaylistViewModel;

	private void AddButton_Click(object? sender, RoutedEventArgs e)
		=> ShowSelectedEntry(vm => vm.AddEntry());

	private void DuplicateButton_Click(object? sender, RoutedEventArgs e)
		=> ShowSelectedEntry(vm => vm.DuplicateSelectedEntry());

	private void RemoveButton_Click(object? sender, RoutedEventArgs e)
		=> _ = ShowSelectedEntryAsync(vm => vm.RemoveSelectedEntriesAsync());

	private void MoveUpButton_Click(object? sender, RoutedEventArgs e)
		=> ShowSelectedEntry(vm => vm.MoveSelectedEntries(-1));

	private void MoveDownButton_Click(object? sender, RoutedEventArgs e)
		=> ShowSelectedEntry(vm => vm.MoveSelectedEntries(1));

	private void MoveToButton_Click(object? sender, RoutedEventArgs e)
		=> ShowSelectedEntry(vm => vm.MoveSelectedEntriesToTarget());

	private void BulkApplyButton_Click(object? sender, RoutedEventArgs e)
		=> ViewModel?.ApplyBulkEdit();

	// An action changes the entries and selects them itself, the selection the grid reports meanwhile is not taken.
	private void OnEntriesSelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (!_runningAction)
			ViewModel?.SelectEntries(EntriesDataGrid.SelectedItems.OfType<IEntry>());
	}

	private void BrowseLogoButton_Click(object? sender, RoutedEventArgs e)
		=> _ = ViewModel?.BrowseLogoAsync();

	private void CopyLogoPathButton_Click(object? sender, RoutedEventArgs e)
		=> _ = ViewModel?.CopyLogoPathAsync();

	// The grid applies the sort after the event and drops the selection, so both are handled afterwards.
	private void OnEntriesSorting(object? sender, DataGridColumnEventArgs e)
	{
		IEntry? selected = ViewModel?.SelectedEntry;
		List<IEntry> selection = [.. ViewModel?.SelectedEntries ?? []];
		Dispatcher.UIThread.Post(() => UpdateSortState(selected, selection));
	}

	// A sorted view no longer shows the playlist order, so reordering is off while it is sorted.
	private void UpdateSortState(IEntry? selected, List<IEntry> selection)
	{
		if (ViewModel is not { } viewModel)
			return;

		viewModel.IsSorted = EntriesDataGrid.CollectionView?.SortDescriptions.Count > 0;

		if (viewModel.SelectedEntry is not null)
			return;

		viewModel.SelectedEntry = selected;

		// Each added row raises a selection change, so the view model takes the selection once at the end.
		_runningAction = true;
		try
		{
			foreach (IEntry entry in selection.Where(entry => !EntriesDataGrid.SelectedItems.Contains(entry)))
				_ = EntriesDataGrid.SelectedItems.Add(entry);
		}
		finally
		{
			_runningAction = false;
		}

		viewModel.SelectEntries(EntriesDataGrid.SelectedItems.OfType<IEntry>());
	}

	private void ShowSelectedEntry(Action<PlaylistViewModel> action)
	{
		if (ViewModel is not { } viewModel)
			return;

		_runningAction = true;
		try
		{
			action(viewModel);
		}
		finally
		{
			_runningAction = false;
		}

		ShowSelection(viewModel);
	}

	private async Task ShowSelectedEntryAsync(Func<PlaylistViewModel, Task> action)
	{
		if (ViewModel is not { } viewModel)
			return;

		_runningAction = true;
		try
		{
			await action(viewModel).ConfigureAwait(true);
		}
		finally
		{
			_runningAction = false;
		}

		ShowSelection(viewModel);
	}

	// The grid shows the entries the view model selected; it reports once at the end, not per added row.
	private void ShowSelection(PlaylistViewModel viewModel)
	{
		List<IEntry> selection = [.. viewModel.SelectedEntries];

		_runningAction = true;
		try
		{
			EntriesDataGrid.SelectedItems.Clear();
			foreach (IEntry entry in selection)
				_ = EntriesDataGrid.SelectedItems.Add(entry);
		}
		finally
		{
			_runningAction = false;
		}

		viewModel.SelectEntries(EntriesDataGrid.SelectedItems.OfType<IEntry>());

		if (selection.Count > 0)
			EntriesDataGrid.ScrollIntoView(selection[0], null);
	}
}