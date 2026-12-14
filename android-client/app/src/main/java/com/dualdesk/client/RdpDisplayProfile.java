package com.dualdesk.client;

import java.util.Arrays;

final class RdpDisplayProfile
{
	static final String AUTOMATIC = "automatic";
	static final String CUSTOM = "custom";
	private static final String[] PRESETS =
	    { "1280x720", "1600x900", "1920x1080", "2560x1440", "3120x1440" };

	private RdpDisplayProfile()
	{
	}

	static String toFreeRdpSize(String profile, String customWidth, String customHeight)
	{
		if (AUTOMATIC.equals(profile))
			return null;
		if (CUSTOM.equals(profile))
			return validateSize(customWidth, customHeight);
		if (Arrays.asList(PRESETS).contains(profile))
			return profile;
		throw new IllegalArgumentException("Select a supported display resolution.");
	}

	private static String validateSize(String widthText, String heightText)
	{
		final int width;
		final int height;
		try
		{
			width = Integer.parseInt(widthText.trim());
			height = Integer.parseInt(heightText.trim());
		}
		catch (NumberFormatException exception)
		{
			throw new IllegalArgumentException("Enter a numeric custom width and height.");
		}

		if (width < 640 || width > 8192 || height < 480 || height > 8192)
			throw new IllegalArgumentException("Custom dimensions must be between 640x480 and 8192x8192.");
		return width + "x" + height;
	}
}
