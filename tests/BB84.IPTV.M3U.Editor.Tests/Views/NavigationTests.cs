// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using Avalonia.Controls;

using BB84.IPTV.M3U.Editor.Application.ViewModels;
using BB84.IPTV.M3U.Editor.Tests.Infrastructure;

namespace BB84.IPTV.M3U.Editor.Tests.Views;

/// <summary>
/// Leaves a screen and comes back, the way the main window does it: the control is created anew
/// and the view model stays.
/// </summary>
[TestClass]
public sealed class NavigationTests
{
	[TestMethod]
	public async Task UnsavedLogoAssignmentsShouldSurviveNavigation()
		=> await UiTest.RunAsync(() =>
		{
			using LogoOverviewViewModel viewModel = ViewModelFactory.CreateLogoOverview();

			LeaveAndReturn(viewModel, () =>
			{
				Assert.IsFalse(viewModel.IsDirty, "Showing the screen is no edit.");
				viewModel.Entries[1].Logo = "/logos/camera.png";
			});

			Assert.IsTrue(viewModel.IsDirty);
			Assert.AreEqual(1, viewModel.SelectedPlaylist?.Id);
			Assert.AreEqual("/logos/camera.png", viewModel.Entries[1].Logo);
		}).ConfigureAwait(false);

	[TestMethod]
	public async Task UnsavedGuideMappingsShouldSurviveNavigation()
		=> await UiTest.RunAsync(() =>
		{
			GuideViewModel viewModel = ViewModelFactory.CreateGuide();

			LeaveAndReturn(viewModel, () =>
			{
				Assert.IsFalse(viewModel.IsDirty, "Showing the screen is no edit.");
				viewModel.Mappings[1].Site = "camera.example";
			});

			Assert.IsTrue(viewModel.IsDirty);
			Assert.AreEqual(1, viewModel.SelectedPlaylist?.Id);
			Assert.AreEqual("camera.example", viewModel.Mappings[1].Site);
		}).ConfigureAwait(false);

	[TestMethod]
	public async Task AnUnsavedCustomChannelShouldSurviveNavigation()
		=> await UiTest.RunAsync(() =>
		{
			CatalogViewModel viewModel = ViewModelFactory.CreateCatalog();

			LeaveAndReturn(viewModel, () =>
			{
				Assert.IsFalse(viewModel.CustomChannels[0].IsDirty, "Showing the screen is no edit.");
				viewModel.NewCustomChannelCommand.Execute();
			});

			Assert.HasCount(2, viewModel.CustomChannels);
			Assert.IsTrue(viewModel.CustomChannels[1].IsNew);
		}).ConfigureAwait(false);

	private static void LeaveAndReturn(object viewModel, Action edit)
	{
		ContentControl host = new() { Content = viewModel };

		UiTest.InWindow(host, _ =>
		{
			edit();
			UiTest.Settle();

			host.Content = ViewModelFactory.CreateMerge();
			UiTest.Settle();

			host.Content = viewModel;
			UiTest.Settle();
		});
	}
}
