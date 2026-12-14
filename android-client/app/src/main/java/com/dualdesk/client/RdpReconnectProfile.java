package com.dualdesk.client;

import java.util.Collections;
import java.util.List;

final class RdpReconnectProfile
{
	private RdpReconnectProfile()
	{
	}

	static List<String> getOptions(boolean enabled)
	{
		return enabled ? Collections.singletonList("auto-reconnect=")
		               : Collections.emptyList();
	}
}
