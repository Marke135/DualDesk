package com.dualdesk.client;

import org.json.JSONException;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.util.UUID;

import javax.net.ssl.HostnameVerifier;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocketFactory;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

final class PinnedControlClient
{
	private static final int CONNECT_TIMEOUT_MS = 5000;
	private static final int READ_TIMEOUT_MS = 8000;
	private static final int MAX_RESPONSE_BYTES = 8192;
	private final PairingConfig config;

	PinnedControlClient(PairingConfig config)
	{
		this.config = config;
	}

	JSONObject pair(String code, String deviceName) throws Exception
	{
		JSONObject payload = new JSONObject();
		payload.put("code", code);
		payload.put("deviceName", deviceName);
		return post("device.pair", payload, null);
	}

	JSONObject send(String type, JSONObject payload, String token) throws Exception
	{
		return post(type, payload, token);
	}

	private JSONObject post(String type, JSONObject payload, String token) throws Exception
	{
		String requestId = UUID.randomUUID().toString();
		JSONObject envelope = new JSONObject();
		envelope.put("version", 1);
		envelope.put("type", type);
		envelope.put("requestId", requestId);
		envelope.put("payload", payload);

		URL url = new URL("https://" + config.host + ":" + config.port + "/v1/control");
		HttpsURLConnection connection = (HttpsURLConnection)url.openConnection();
		connection.setSSLSocketFactory(createPinnedSocketFactory(config.certificateFingerprint));
		connection.setHostnameVerifier(permissiveHostnameVerifier());
		connection.setConnectTimeout(CONNECT_TIMEOUT_MS);
		connection.setReadTimeout(READ_TIMEOUT_MS);
		connection.setRequestMethod("POST");
		connection.setDoOutput(true);
		connection.setRequestProperty("Content-Type", "application/json; charset=utf-8");
		connection.setRequestProperty("Accept", "application/json");
		if (token != null)
			connection.setRequestProperty("Authorization", "Bearer " + token);

		byte[] body = envelope.toString().getBytes(StandardCharsets.UTF_8);
		connection.setFixedLengthStreamingMode(body.length);
		try
		{
			try (OutputStream output = connection.getOutputStream())
			{
				output.write(body);
			}

			int status = connection.getResponseCode();
			InputStream responseStream = status >= 400
			                                 ? connection.getErrorStream()
			                                 : connection.getInputStream();
			JSONObject response = new JSONObject(readBounded(responseStream));
			validateResponse(response, requestId, expectedResponseType(type));
			if (status >= 400 || "error".equals(response.optString("type")))
				throw new IllegalStateException(response.getJSONObject("payload").optString(
				    "message", "The server rejected the request."));
			return response;
		}
		catch (JSONException exception)
		{
			throw new IllegalStateException("The server returned an invalid control response.", exception);
		}
		finally
		{
			connection.disconnect();
		}
	}

	private static String expectedResponseType(String requestType)
	{
		switch (requestType)
		{
			case "device.pair":
				return "device.paired";
			case "server.query":
				return "server.status";
			case "device.revoke":
				return "device.revoke";
			case "workspace.status":
			case "workspace.start":
			case "workspace.stop":
				return "workspace.state";
			default:
				throw new IllegalArgumentException("The control message type is unsupported.");
		}
	}

	private static void validateResponse(
	    JSONObject response, String requestId, String expectedType) throws JSONException
	{
		if (response.optInt("version", -1) != 1 ||
		    !requestId.equals(response.optString("requestId")) ||
		    response.optJSONObject("payload") == null ||
		    !(expectedType.equals(response.optString("type")) ||
		      "error".equals(response.optString("type"))))
			throw new IllegalStateException("The server response did not match the request.");
	}

	private static String readBounded(InputStream input) throws Exception
	{
		if (input == null)
			throw new IllegalStateException("The server returned an empty response.");
		try (InputStream source = input; ByteArrayOutputStream output = new ByteArrayOutputStream())
		{
			byte[] buffer = new byte[1024];
			int total = 0;
			int count;
			while ((count = source.read(buffer)) != -1)
			{
				total += count;
				if (total > MAX_RESPONSE_BYTES)
					throw new IllegalStateException("The server response exceeded the size limit.");
				output.write(buffer, 0, count);
			}
			return output.toString(StandardCharsets.UTF_8.name());
		}
	}

	private static SSLSocketFactory createPinnedSocketFactory(String fingerprint) throws Exception
	{
		byte[] expected = hexToBytes(fingerprint);
		X509TrustManager trustManager = new X509TrustManager()
		{
			@Override
			public void checkClientTrusted(X509Certificate[] chain, String authType)
			{
				throw new UnsupportedOperationException("Client certificates are not used.");
			}

			@Override
			public void checkServerTrusted(X509Certificate[] chain, String authType)
			    throws CertificateException
			{
				if (chain == null || chain.length == 0)
					throw new CertificateException("The server did not present a certificate.");
				chain[0].checkValidity();
				try
				{
					byte[] actual = MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded());
					if (!MessageDigest.isEqual(expected, actual))
						throw new CertificateException("The server certificate fingerprint does not match the QR.");
				}
				catch (CertificateException exception)
				{
					throw exception;
				}
				catch (Exception exception)
				{
					throw new CertificateException("Could not validate the pinned server certificate.", exception);
				}
			}

			@Override
			public X509Certificate[] getAcceptedIssuers()
			{
				return new X509Certificate[0];
			}
		};

		SSLContext sslContext = SSLContext.getInstance("TLS");
		sslContext.init(null, new TrustManager[] { trustManager }, null);
		return sslContext.getSocketFactory();
	}

	private static HostnameVerifier permissiveHostnameVerifier()
	{
		return (hostname, session) -> true;
	}

	private static byte[] hexToBytes(String value)
	{
		if (value == null || value.length() != 64)
			throw new IllegalArgumentException("The pinned certificate fingerprint is invalid.");
		byte[] bytes = new byte[32];
		for (int index = 0; index < bytes.length; index++)
		{
			int high = Character.digit(value.charAt(index * 2), 16);
			int low = Character.digit(value.charAt(index * 2 + 1), 16);
			if (high < 0 || low < 0)
				throw new IllegalArgumentException("The pinned certificate fingerprint is invalid.");
			bytes[index] = (byte)((high << 4) + low);
		}
		return bytes;
	}
}
