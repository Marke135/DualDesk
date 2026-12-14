package com.dualdesk.client;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertThrows;

import org.junit.Test;

public class PairingConfigTest
{
	private static final String FINGERPRINT = "A".repeat(64);

	@Test
	public void parsesPinnedLanServerConfiguration()
	{
		PairingConfig config = PairingConfig.parse(
		    "dualdesk://pair?host=192.168.1.12&port=47821&fingerprint=" +
		    FINGERPRINT + "&version=1");

		assertEquals("192.168.1.12", config.host);
		assertEquals(47821, config.port);
		assertEquals(FINGERPRINT, config.certificateFingerprint);
	}

	@Test
	public void roundTripsServerConfigurationJson()
	{
		PairingConfig original = PairingConfig.parse(
		    "dualdesk://pair?host=pc.local&port=47821&fingerprint=" +
		    FINGERPRINT.toLowerCase() + "&version=1");

		PairingConfig restored = PairingConfig.fromJson(original.toJson());

		assertEquals(original.host, restored.host);
		assertEquals(original.port, restored.port);
		assertEquals(original.certificateFingerprint, restored.certificateFingerprint);
	}

	@Test
	public void rejectsWrongSchemeUnsupportedVersionAndUnpinnedCertificate()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse("https://pair?version=1"));
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&port=47821&fingerprint=" +
		                 FINGERPRINT + "&version=2"));
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&port=47821&fingerprint=bad&version=1"));
	}

	@Test
	public void rejectsDuplicateQueryFields()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&host=other.local&port=47821&fingerprint=" +
		                 FINGERPRINT + "&version=1"));
	}

	@Test
	public void rejectsMissingPortAndUnexpectedQrFields()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&fingerprint=" +
		                 FINGERPRINT + "&version=1"));
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&port=47821&fingerprint=" +
		                 FINGERPRINT + "&version=1&token=secret"));
	}

	@Test
	public void rejectsMalformedQueryComponents()
	{
		assertThrows(IllegalArgumentException.class,
		             () -> PairingConfig.parse(
		                 "dualdesk://pair?host=pc.local&port=47821&fingerprint=" +
		                 FINGERPRINT + "&version=1&unexpected"));
	}
}
