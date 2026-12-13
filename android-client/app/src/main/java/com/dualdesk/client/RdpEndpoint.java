package com.dualdesk.client;

import java.util.regex.Pattern;
import java.util.Objects;

final class RdpEndpoint
{
	private static final Pattern HOST_LABEL =
	    Pattern.compile("[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?");
	private static final int DEFAULT_PORT = 3389;

	private final String host;
	private final int port;

	private RdpEndpoint(String host, int port)
	{
		this.host = host;
		this.port = port;
	}

	static RdpEndpoint parse(String rawHost, String rawPort)
	{
		String host = rawHost == null ? "" : rawHost.trim();
		String portText = rawPort == null ? "" : rawPort.trim();

		if (!isValidHost(host))
			throw new IllegalArgumentException("Enter a valid IPv4 address or host name.");

		int port = DEFAULT_PORT;
		if (!portText.isEmpty())
		{
			try
			{
				port = Integer.parseInt(portText);
			}
			catch (NumberFormatException exception)
			{
				throw new IllegalArgumentException("Port must be a number from 1 to 65535.");
			}
		}

		if (port < 1 || port > 65535)
			throw new IllegalArgumentException("Port must be a number from 1 to 65535.");

		return new RdpEndpoint(host, port);
	}

	String getHost()
	{
		return host;
	}

	int getPort()
	{
		return port;
	}

	String toStorageKey()
	{
		return host + "|" + port;
	}

	static RdpEndpoint fromStorageKey(String storageKey)
	{
		if (storageKey == null)
			throw new IllegalArgumentException("Saved computer entry is invalid.");

		String[] parts = storageKey.split("\\|", -1);
		if (parts.length != 2)
			throw new IllegalArgumentException("Saved computer entry is invalid.");

		return parse(parts[0], parts[1]);
	}

	@Override
	public String toString()
	{
		return host + ":" + port;
	}

	@Override
	public boolean equals(Object other)
	{
		if (this == other)
			return true;
		if (!(other instanceof RdpEndpoint))
			return false;

		RdpEndpoint endpoint = (RdpEndpoint) other;
		return port == endpoint.port && host.equals(endpoint.host);
	}

	@Override
	public int hashCode()
	{
		return Objects.hash(host, port);
	}

	private static boolean isValidHost(String host)
	{
		if (host.isEmpty() || host.length() > 253 || host.startsWith(".") ||
		    host.endsWith(".") || host.contains(":"))
			return false;

		String[] labels = host.split("\\.", -1);
		if (isDottedDecimal(host))
		{
			if (labels.length != 4)
				return false;

			for (String label : labels)
			{
				if (label.length() > 3 || Integer.parseInt(label) > 255)
					return false;
			}
			return true;
		}

		for (String label : labels)
		{
			if (label.length() > 63 || !HOST_LABEL.matcher(label).matches())
				return false;
		}
		return true;
	}

	private static boolean isDottedDecimal(String host)
	{
		for (int i = 0; i < host.length(); i++)
		{
			char character = host.charAt(i);
			if (character != '.' && (character < '0' || character > '9'))
				return false;
		}
		return true;
	}
}
