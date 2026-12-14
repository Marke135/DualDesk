package com.dualdesk.client;

import static org.junit.Assert.assertEquals;

import java.util.Arrays;
import import java.util.Collections;
import java.util.List;

import org.junit.Test;

public class RdpAudioProfileTest
{
	@Test
	public void enabledRequestsSoundRedirectionToTheClient()
	{
		assertEquals(Arrays.asList("sound=", "audio-mode=0"),
		             RdpAudioProfile.getOptions(true));
	}

	@Test
	public void disabledExplicitlyDisablesAudioRedirection()
	{
		assertEquals(Collections.singletonList("audio-mode=2"),
		             RdpAudioProfile.getOptions(false));
	}
}
