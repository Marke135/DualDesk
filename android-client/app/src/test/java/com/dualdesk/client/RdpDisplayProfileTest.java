package com.dualdesk.client;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertThrows;

import org.junit.Test;

public class RdpDisplayProfileTest
{
	@Test
	public void automaticUsesDeviceResolution()
	{
		assertNull(RdpDisplayProfile.toFreeRdpSize(RdpDisplayProfile.AUTOMATIC, "", ""));
	}

	@Test
	public void presetResolutionIsPassedToFreeRdp()
	{
		assertEquals("1920x1080",
		             RdpDisplayProfile.toFreeRdpSize("1920x1080", "", ""));
		assertEquals("3120x1440",
		             RdpDisplayProfile.toFreeRdpSize("3120x1440", "", ""));
	}

	@Test
	public void customResolutionIsValidated()
	{
		assertEquals("1440x900",
		             RdpDisplayProfile.toFreeRdpSize(RdpDisplayProfile.CUSTOM, "1440", "900"));
		assertThrows(IllegalArgumentException.class,
		             () -> RdpDisplayProfile.toFreeRdpSize(RdpDisplayProfile.CUSTOM, "bad", "900"));
		assertThrows(IllegalArgumentException.class,
		             () -> RdpDisplayProfile.toFreeRdpSize(RdpDisplayProfile.CUSTOM, "320", "200"));
	}

	@Test
	public void rejectsUnsupportedPreset()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> RdpDisplayProfile.toFreeRdpSize("9999x9999", "", ""));
	}
}
