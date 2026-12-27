// Copyright: 2026 Robert Peter Meyer
// License: MIT
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using BB84.IPTV.M3U.Editor.Services;

namespace BB84.IPTV.M3U.Editor.Markup;

/// <summary>
/// Shows the logo of an entry in an <see cref="Image"/>, and loads a remote logo without blocking
/// the view.
/// </summary>
/// <remarks>
/// A value converter has to answer at once, so a logo that has to be downloaded first is set by
/// this attached property once it is there, unless the image shows another logo by then.
/// </remarks>
public static class LogoImage
{
	/// <summary>
	/// Identifies the attached property that holds the logo value of an image.
	/// </summary>
	public static readonly AttachedProperty<string?> LogoProperty =
		AvaloniaProperty.RegisterAttached<Image, string?>("Logo", typeof(LogoImage));

	static LogoImage()
		=> LogoProperty.Changed.AddClassHandler<Image>(OnLogoChanged);

	/// <summary>
	/// Gets the logo value of an image.
	/// </summary>
	/// <param name="image">The image the logo is shown in.</param>
	/// <returns>The logo value.</returns>
	public static string? GetLogo(Image image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return image.GetValue(LogoProperty);
	}

	/// <summary>
	/// Sets the logo value of an image.
	/// </summary>
	/// <param name="image">The image the logo is shown in.</param>
	/// <param name="value">The <c>tvg-logo</c> of an entry, a cached URL, a path or a remote URL.</param>
	public static void SetLogo(Image image, string? value)
	{
		ArgumentNullException.ThrowIfNull(image);
		image.SetValue(LogoProperty, value);
	}

	private static void OnLogoChanged(Image image, AvaloniaPropertyChangedEventArgs e)
	{
		string? logo = e.NewValue as string;
		LogoImageService? service = LogoImageService.Current;

		// Cleared first, so a recycled row never shows the logo of its last entry while it waits. A
		// logo that is in memory already comes back at once, before the image is drawn again.
		image.Source = null;

		if (service is not null)
			_ = LoadAsync(image, service, logo);
	}

	private static async Task LoadAsync(Image image, LogoImageService service, string? logo)
	{
		IImage? loaded = await service.GetImageAsync(logo).ConfigureAwait(true);

		// A recycled row may show another entry by now.
		if (string.Equals(GetLogo(image), logo, StringComparison.Ordinal))
			image.Source = loaded;
	}
}
