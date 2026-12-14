package com.dualdesk.client;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;

import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.SecureRandom;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

final class PairingStore
{
	private static final String PREFERENCES = "dualdesk_pairing";
	private static final String VALUE = "encrypted_pairing";
	private static final String KEY_ALIAS = "dualdsk_control_pairing_v1";
	private static final String ANDROID_KEY_STORE = "AndroidKeyStore";
	private static final String TRANSFORMATION = "AES/GCM/NoPadding";
	private final SharedPreferences preferences;

	PairingStore(Context context)
	{
		preferences = context.getSharedPreferences(PREFERENCES, Context.MODE_PRIVATE);
	}

	void save(PairedServer server)
	{
		try
		{
			byte[] iv = new byte[12];
			new SecureRandom().nextBytes(iv);
			Cipher cipher = Cipher.getInstance(TRANSFORMATION);
			cipher.init(Cipher.ENCRYPT_MODE, getOrCreateKey(), new GCMParameterSpec(128, iv));
			byte[] encrypted = cipher.doFinal(server.toJson().getBytes(StandardCharsets.UTF_8));
			String value = Base64.encodeToString(iv, Base64.NO_WRAP) + ":" +
			               Base64.encodeToString(encrypted, Base64.NO_WRAP);
			if (!preferences.edit().putString(VALUE, value).commit())
				throw new IllegalStateException("Could not save encrypted pairing information.");
		}
		catch (Exception exception)
		{
			throw new IllegalStateException("Could not encrypt and save device pairing.", exception);
		}
	}

	PairedServer load()
	{
		String stored = preferences.getString(VALUE, null);
		if (stored == null)
			return null;

		try
		{
			String[] parts = stored.split(":", -1);
			if (parts.length != 2)
				throw new IllegalStateException("Saved pairing information is malformed.");
			byte[] iv = Base64.decode(parts[0], Base64.NO_WRAP);
			byte[] encrypted = Base64.decode(parts[1], Base64.NO_WRAP);
			Cipher cipher = Cipher.getInstance(TRANSFORMATION);
			cipher.init(Cipher.DECRYPT_MODE, getOrCreateKey(), new GCMParameterSpec(128, iv));
			String json = new String(cipher.doFinal(encrypted), StandardCharsets.UTF_8);
			return PairedServer.fromJson(json);
		}
		catch (Exception exception)
		{
			throw new IllegalStateException("Could not decrypt saved device pairing.", exception);
		}
	}

	void clear()
	{
		if (!preferences.edit().remove(VALUE).commit())
			throw new IllegalStateException("Could not remove saved pairing information.");
	}

	private static SecretKey getOrCreateKey() throws Exception
	{
		KeyStore keyStore = KeyStore.getInstance(ANDROID_KEY_STORE);
		keyStore.load(null);
		if (keyStore.containsAlias(KEY_ALIAS))
			return ((KeyStore.SecretKeyEntry)keyStore.getEntry(KEY_ALIAS, null)).getSecretKey();

		KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,
		                                                   ANDROID_KEY_STORE);
		generator.init(new KeyGenParameterSpec.Builder(KEY_ALIAS,
		                                               KeyProperties.PURPOSE_ENCRYPT |
		                                                   KeyProperties.PURPOSE_DECRYPT)
		                   .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
		                   .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
		                   .setRandomizedEncryptionRequired(true)
		                   .build());
		return generator.generateKey();
	}
}
