package com.dualdesk.client;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;

final class RdpAudioProfile
{
	private RdpAudioProfile()
	{
	}

	static List<String> getOptions(boolean enabled)
	{
		return enabled
		           ? Collections.unmodifiableList(Arrays.asList("sound=", "audio-mode=0"))
		           : Collections.singletonList("audio-mode=2");
	}
}
