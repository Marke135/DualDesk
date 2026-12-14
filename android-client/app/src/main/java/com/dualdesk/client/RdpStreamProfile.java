package com.dualdesk.client;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

final class RdpStreamProfile
{
	static final String STANDARD = "standard";
	static final String GAMING = "gaming";
	private static final List<String> GAMING_OPTIONS = Collections.unmodifiableList(
	    Arrays.asList("network=lan", "gfx=", "wallpaper=-", "window-drag=-",
	                  "menu-anims=-", "themes=-", "fonts=-"));

	private RdpStreamProfile()
	{
	}

	static List<String> getOptions(String profile)
	{
		if (STANDARD.equals(profile))
			return Collections.emptyList();
		if (GAMING.equals(profile))
			return GAMING_OPTIONS;
		throw new IllegalArgumentException("Select a supported connection profile.");
	}
}
