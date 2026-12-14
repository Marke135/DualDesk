package com.dualdesk.client;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertThrows;
import static org.junit.Assert.assertTrue;

import java.util.Collections;
import java.util.List;

import org.junit.Test;

public class RdpStreamProfileTest
{
	@Test
	public void standardProfileDoesNotOverrideDefaultRdpTuning()
	{
		assertEquals(Collections.emptyList(), RdpStreamProfile.getOptions("standard"));
	}

	@Test
	public void gameProfileRequestsLanGraphicsAndReducedVisualEffects()
	{
		List<String> options = RdpStreamProfile.getOptions("gaming");

		assertTrue(options.contains("network=lan"));
		assertTrue(options.contains("gfx="));
		assertTrue(options.contains("wallpaper=-"));
		assertTrue(options.contains("menu-anims=-"));
	}

	@Test
	public void rejectsUnknownProfile()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> RdpStreamProfile.getOptions("unknown"));
	}
}
