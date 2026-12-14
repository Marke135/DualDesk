package com.dualdesk.client;

import static org.junit.Assert.assertEquals;

import java.util.Collections;

import org.junit.Test;

public class RdpReconnectProfileTest
{
	@Test
	public void enabledRequestsFreeRdpAutoReconnect()
	{
		assertEquals(Collections.singletonList("auto-reconnect="),
		             RdpReconnectProfile.getOptions(true));
	}

	@Test
	public void disabledLeavesReconnectDisabled()
	{
		assertEquals(Collections.emptyList(), RdpReconnectProfile.getOptions(false));
	}
}
