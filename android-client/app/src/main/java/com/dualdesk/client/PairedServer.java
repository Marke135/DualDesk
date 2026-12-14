package com.dualdesk.client;

final class PairedServer
{
	final PairingConfig config;
	final String deviceId;
	final String accessToken;

	PairedServer(PairingConfig config, String deviceId, String accessToken)
	{
		this.config = config;
		this.deviceId = deviceId;
		this.accessToken = accessToken;
	}

	String toJson()
	{
		return "{\"config\":" + config.toJson() +
		       ",\"deviceId\":\"" + deviceId +
		       "\",\"accessToken\":\"" + accessToken + "\"}";
	}

	static PairedServer fromJson(String json)
	{
		try
		{
			org.json.JSONObject object = new org.json.JSONObject(json);
			return new PairedServer(
			    PairingConfig.fromJson(object.getJSONObject("config").toString()),
			    object.getString("deviceId"),
			    object.getString("accessToken"));
		}
		catch (org.json.JSONException exception)
		{
			throw new IllegalArgumentException("Saved pairing information is invalid.", exception);
		}
	}
}
