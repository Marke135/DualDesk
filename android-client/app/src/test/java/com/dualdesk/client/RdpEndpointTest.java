package com.dualdesk.client;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertThrows;

import org.junit.Test;

public class RdpEndpointTest
{
	@Test
	public void parsesIpv4AndDefaultPort()
	{
		RdpEndpoint endpoint = RdpEndpoint.parse(" 192.168.1.10 ", "");

		assertEquals("192.168.1.10", endpoint.getHost());
		assertEquals(3389, endpoint.getPort());
	}

	@Test
	public void parsesLanHostnameAndExplicitPort()
	{
		RdpEndpoint endpoint = RdpEndpoint.parse("office-pc.local", "3390");

		assertEquals("office-pc.local", endpoint.getHost());
		assertEquals(3390, endpoint.getPort());
	}

	@Test
	public void rejectsUriSyntaxAndInvalidIpv4()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> RdpEndpoint.parse("rdp://pc.local/path", "3389"));
		assertThrows(IllegalArgumentException.class,
		             () -> RdpEndpoint.parse("192.168.1.999", "3389"));
	}

	@Test
	public void rejectsInvalidPorts()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> RdpEndpoint.parse("pc.local", "0"));
		assertThrows(IllegalArgumentException.class,
		             () -> RdpEndpoint.parse("pc.local", "65536"));
		assertThrows(IllegalArgumentException.class,
		             () -> RdpEndpoint.parse("pc.local", "rdp"));
	}
}
