package com.dualdesk.client;

import java.net.URI;
import java.net.URLDecoder;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import java.util.HashMap;
import java.util.Map;
import java.util.Arrays;
import java.util.regex.Pattern;

final class PairingConfig
{
	private static final Pattern SHA256_FINGERPRINT = Pattern.compile("[A-Fa-f0-9]{64}");

	final String host;
	final int port;
	final String certificateFingerprint;

	private PairingConfig(String host, int port, String certificateFingerprint)
	{
		this.host = host;
		this.port = port;
		this.certificateFingerprint = certificateFingerprint.toUpperCase(Locale.ROOT);
	}

	static PairingConfig parse(String contents)
	{
		try
		{
			URI uri = new URI(contents == null ? "" : contents);
			if (!"dualdesk".equals(uri.getScheme()) || !"pair".equals(uri.getHost()) ||
			    uri.getPort() != -1 || uri.getRawUserInfo() != null ||
			    (uri.getRawPath() != null && !uri.getRawPath().isEmpty()) ||
			    uri.getRawFragment() != null)
				throw new IllegalArgumentException("This QR code is not a DualDesk pairing code.");

			Map<String, String> parameters = parseQuery(uri.getRawQuery());
			if (!parameters.keySet().equals(new java.util.HashSet<>(
			        Arrays.asList("version", "host", "port", "fingerprint"))))
				throw new IllegalArgumentException(
				    "The DualDesk QR code contains unexpected fields.");
			String version = parameters.get("version");
			String host = parameters.get("host");
			String portText = parameters.get("port");
			String fingerprint = parameters.get("fingerprint");
			if (!"1".equals(version) || fingerprint == null ||
			    !SHA256_FINGERPRINT.matcher(fingerprint).matches() ||
			    portText == null || portText.isEmpty())
				throw new IllegalArgumentException(
				    "The DualDesk QR code is incomplete or unsupported.");

			RdpEndpoint endpoint = RdpEndpoint.parse(host, portText);
			return new PairingConfig(endpoint.getHost(), endpoint.getPort(), fingerprint);
		}
		catch (java.net.URISyntaxException exception)
		{
			throw new IllegalArgumentException("The DualDesk QR code is malformed.", exception);
		}
	}

	String toJson()
	{
		return "{\"host\":\"" + host + "\",\"port\":" + port +
		       ",\"fingerprint\":\"" + certificateFingerprint + "\"}";
	}

	static PairingConfig fromJson(String json)
	{
		try
		{
			org.json.JSONObject object = new org.json.JSONObject(json);
			return parse("dualdesk://pair?version=1&host=" +
			             object.getString("host") +
			             "&port=" + object.getInt("port") +
			             "&fingerprint=" + object.getString("fingerprint"));
		}
		catch (org.json.JSONException exception)
		{
			throw new IllegalArgumentException("Saved pairing information is invalid.", exception);
		}
	}

	private static Map<String, String> parseQuery(String query)
	{
		Map<String, String> parameters = new HashMap<>();
		if (query == null || query.isEmpty())
			return parameters;

		for (String pair : query.split("&"))
		{
			String[] parts = pair.split("=", 2);
			if (parts.length != 2 || parts[0].isEmpty())
				throw new IllegalArgumentException("The DualDesk QR code has malformed fields.");

			String key = decode(parts[0]);
			String value = decode(parts[1]);
			if (parameters.put(key, value) != null)
				throw new IllegalArgumentException("The DualDesk QR code has duplicate fields.");
		}
		return parameters;
	}

	private static String decode(String value)
	{
		try
		{
			return URLDecoder.decode(value, StandardCharsets.UTF_8.name());
		}
		catch (java.io.UnsupportedEncodingException exception)
		{
			throw new IllegalStateException("UTF-8 URL decoding is unavailable.", exception);
		}
	}
}
