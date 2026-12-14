package com.dualdesk.client;

import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.View;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.Spinner;
import android.widget.TextView;

import androidx.activity.result.ActivityResultLauncher;
import androidx.appcompat.app.AppCompatActivity;

import com.journeyapps.barcodescanner.ScanContract;
import com.journeyapps.barcodescanner.ScanOptions;
import com.freerdp.freerdpcore.presentation.SessionActivity;

import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

import org.json.JSONObject;

public final class MainActivity extends AppCompatActivity
{
	private static final String PREFERENCES_NAME = "dualdesk_client";
	private static final String SAVED_ENDPOINTS_KEY = "saved_rdp_endpoints";
	private static final String DISPLAY_PROFILE_KEY = "rdp_display_profile";
	private static final String DISPLAY_WIDTH_KEY = "rdp_display_width";
	private static final String DISPLAY_HEIGHT_KEY = "rdp_display_height";
	private static final String STREAM_PROFILE_KEY = "rdp_stream_profile";
	private static final String AUDIO_ENABLED_KEY = "rdp_audio_enabled";
	private static final String AUTO_RECONNECT_KEY = "rdp_auto_reconnect";

	private EditText hostInput;
	private EditText portInput;
	private EditText displayWidthInput;
	private EditText displayHeightInput;
	private CheckBox audioEnabledCheckbox;
	private CheckBox autoReconnectCheckbox;
	private TextView statusView;
	private Spinner savedEndpointsSpinner;
	private Spinner displayProfileSpinner;
	private Spinner streamProfileSpinner;
	private ArrayAdapter<RdpEndpoint> savedEndpointsAdapter;
	private TextView pairedServerView;
	private PairingStore pairingStore;
	private PairedServer pairedServer;
	private PairingConfig pendingPairingConfig;
	private final ExecutorService controlExecutor = Executors.newSingleThreadExecutor();
	private final ActivityResultLauncher<ScanOptions> qrScanner =
	    registerForActivityResult(new ScanContract(), result -> {
		    if (result.getContents() == null)
			    return;
		    try
		    {
			    pendingPairingConfig = PairingConfig.parse(result.getContents());
			    promptForPairingCode();
		    }
		    catch (IllegalArgumentException exception)
		    {
			    statusView.setText(exception.getMessage());
		    }
	    });

	@Override
	protected void onCreate(Bundle savedInstanceState)
	{
		super.onCreate(savedInstanceState);
		setContentView(R.layout.activity_main);

		hostInput = findViewById(R.id.host_input);
		portInput = findViewById(R.id.port_input);
		displayWidthInput = findViewById(R.id.display_width_input);
		displayHeightInput = findViewById(R.id.display_height_input);
		audioEnabledCheckbox = findViewById(R.id.audio_enabled_checkbox);
		autoReconnectCheckbox = findViewById(R.id.auto_reconnect_checkbox);
		statusView = findViewById(R.id.status_text);
		pairedServerView = findViewById(R.id.paired_server_text);
		pairingStore = new PairingStore(this);
		try
		{
			pairedServer = pairingStore.load();
			updatePairedServerStatus();
		}
		catch (IllegalStateException exception)
		{
			statusView.setText(exception.getMessage());
		}
		savedEndpointsSpinner = findViewById(R.id.saved_endpoints_spinner);
		savedEndpointsAdapter = new ArrayAdapter<>(this,
		        R.layout.saved_endpoint_spinner_item, new ArrayList<>());
		savedEndpointsAdapter.setDropDownViewResource(R.layout.saved_endpoint_dropdown_item);
		savedEndpointsSpinner.setAdapter(savedEndpointsAdapter);
		displayProfileSpinner = findViewById(R.id.display_profile_spinner);
		ArrayAdapter<CharSequence> displayProfileAdapter = ArrayAdapter.createFromResource(
		    this, R.array.display_profiles, R.layout.saved_endpoint_spinner_item);
		displayProfileAdapter.setDropDownViewResource(R.layout.saved_endpoint_dropdown_item);
		displayProfileSpinner.setAdapter(displayProfileAdapter);
		SharedPreferences preferences = getSharedPreferences(PREFERENCES_NAME, MODE_PRIVATE);
		audioEnabledCheckbox.setChecked(preferences.getBoolean(AUDIO_ENABLED_KEY, true));
		autoReconnectCheckbox.setChecked(preferences.getBoolean(AUTO_RECONNECT_KEY, true));
		displayWidthInput.setText(preferences.getString(DISPLAY_WIDTH_KEY, "1920"));
		displayHeightInput.setText(preferences.getString(DISPLAY_HEIGHT_KEY, "1080"));
		String displayProfile = preferences.getString(DISPLAY_PROFILE_KEY, RdpDisplayProfile.AUTOMATIC);
		int displayProfileIndex = 0;
		String[] displayProfileValues = getResources().getStringArray(R.array.display_profile_values);
		for (int i = 0; i < displayProfileValues.length; i++)
		{
			if (displayProfile.equals(displayProfileValues[i]))
			{
				displayProfileIndex = i;
				break;
			}
		}
		displayProfileSpinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener()
		{
			@Override
			public void onItemSelected(AdapterView<?> parent, View view, int position, long id)
			{
				findViewById(R.id.custom_display_size).setVisibility(
				    RdpDisplayProfile.CUSTOM.equals(displayProfileValues[position])
				        ? View.VISIBLE
				        : View.GONE);
			}

			@Override
			public void onNothingSelected(AdapterView<?> parent)
			{
			}
		});
		displayProfileSpinner.setSelection(displayProfileIndex);
		findViewById(R.id.custom_display_size).setVisibility(
		    RdpDisplayProfile.CUSTOM.equals(displayProfileValues[displayProfileIndex])
		        ? View.VISIBLE
		        : View.GONE);
		streamProfileSpinner = findViewById(R.id.stream_profile_spinner);
		ArrayAdapter<CharSequence> streamProfileAdapter = ArrayAdapter.createFromResource(
		    this, R.array.stream_profiles, R.layout.saved_endpoint_spinner_item);
		streamProfileAdapter.setDropDownViewResource(R.layout.saved_endpoint_dropdown_item);
		streamProfileSpinner.setAdapter(streamProfileAdapter);
		String[] streamProfileValues = getResources().getStringArray(R.array.stream_profile_values);
		String streamProfile = preferences.getString(
		    STREAM_PROFILE_KEY, RdpStreamProfile.STANDARD);
		int streamProfileIndex = 0;
		for (int i = 0; i < streamProfileValues.length; i++)
		{
			if (streamProfile.equals(streamProfileValues[i]))
			{
				streamProfileIndex = i;
				break;
			}
		}
		streamProfileSpinner.setSelection(streamProfileIndex);
		savedEndpointsSpinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener()
		{
			@Override
			public void onItemSelected(AdapterView<?> parent, View view, int position, long id)
			{
				RdpEndpoint endpoint = savedEndpointsAdapter.getItem(position);
				if (endpoint != null)
				{
					hostInput.setText(endpoint.getHost());
					portInput.setText(String.valueOf(endpoint.getPort()));
				}
			}

			@Override
			public void onNothingSelected(AdapterView<?> parent)
			{
			}
		});

		Button connectButton = findViewById(R.id.connect_button);
		connectButton.setOnClickListener(view -> connect());
		Button saveButton = findViewById(R.id.save_computer_button);
		saveButton.setOnClickListener(view -> saveComputer());
		Button forgetButton = findViewById(R.id.forget_computer_button);
		forgetButton.setOnClickListener(view -> forgetSelectedComputer());
		Button pairButton = findViewById(R.id.pair_server_button);
		pairButton.setOnClickListener(view -> scanPairingQr());
		Button workspaceStatusButton = findViewById(R.id.workspace_status_button);
		workspaceStatusButton.setOnClickListener(view -> requestWorkspace("workspace.status"));
		Button startWorkspaceButton = findViewById(R.id.start_workspace_button);
		startWorkspaceButton.setOnClickListener(view -> requestWorkspace("workspace.start"));
		Button stopWorkspaceButton = findViewById(R.id.stop_workspace_button);
		stopWorkspaceButton.setOnClickListener(view -> requestWorkspace("workspace.stop"));
		Button revokePairingButton = findViewById(R.id.revoke_pairing_button);
		revokePairingButton.setOnClickListener(view -> revokePairing());
		loadSavedComputers();
	}

	@Override
	protected void onDestroy()
	{
		controlExecutor.shutdownNow();
		super.onDestroy();
	}

	private void connect()
	{
		final RdpEndpoint endpoint;
		try
		{
			endpoint = RdpEndpoint.parse(hostInput.getText().toString(),
			                            portInput.getText().toString());
		}
		catch (IllegalArgumentException exception)
		{
			statusView.setText(exception.getMessage());
			return;
		}

		openSession(endpoint);
	}

	private void saveComputer()
	{
		final RdpEndpoint endpoint;
		try
		{
			endpoint = RdpEndpoint.parse(hostInput.getText().toString(),
			                            portInput.getText().toString());
		}
		catch (IllegalArgumentException exception)
		{
			statusView.setText(exception.getMessage());
			return;
		}

		Set<String> saved = getSavedEndpointKeys();
		saved.add(endpoint.toStorageKey());
		saveEndpointKeys(saved);
		refreshSavedComputers(endpoint);
		statusView.setText(R.string.computer_saved);
	}

	private void forgetSelectedComputer()
	{
		RdpEndpoint selected = (RdpEndpoint) savedEndpointsSpinner.getSelectedItem();
		if (selected == null)
		{
			statusView.setText(R.string.no_saved_computer_selected);
			return;
		}

		Set<String> saved = getSavedEndpointKeys();
		saved.remove(selected.toStorageKey());
		saveEndpointKeys(saved);
		refreshSavedComputers(null);
		statusView.setText(R.string.computer_forgotten);
	}

	private Set<String> getSavedEndpointKeys()
	{
		SharedPreferences preferences = getSharedPreferences(PREFERENCES_NAME, MODE_PRIVATE);
		return new HashSet<>(preferences.getStringSet(SAVED_ENDPOINTS_KEY, new HashSet<>()));
	}

	private void saveEndpointKeys(Set<String> saved)
	{
		getSharedPreferences(PREFERENCES_NAME, MODE_PRIVATE)
		        .edit()
		        .putStringSet(SAVED_ENDPOINTS_KEY, saved)
		        .apply();
	}

	private void loadSavedComputers()
	{
		refreshSavedComputers(null);
	}

	private void refreshSavedComputers(RdpEndpoint selected)
	{
		List<RdpEndpoint> saved = new ArrayList<>();
		for (String key : getSavedEndpointKeys())
		{
			try
			{
				saved.add(RdpEndpoint.fromStorageKey(key));
			}
			catch (IllegalArgumentException exception)
			{
				statusView.setText(R.string.invalid_saved_computer);
			}
		}
		Collections.sort(saved, Comparator.comparing(RdpEndpoint::toString));
		refreshSavedComputers(saved, selected);
	}

	private void refreshSavedComputers(List<RdpEndpoint> saved, RdpEndpoint selected)
	{
		savedEndpointsAdapter.clear();
		savedEndpointsAdapter.addAll(saved);
		if (selected != null)
		{
			int position = savedEndpointsAdapter.getPosition(selected);
			if (position >= 0)
				savedEndpointsSpinner.setSelection(position);
		}
	}

	private void openSession(RdpEndpoint endpoint)
	{
		String profile = displayProfileSpinner.getSelectedItemPosition() >= 0
		                     ? getResources().getStringArray(R.array.display_profile_values)
		                           [displayProfileSpinner.getSelectedItemPosition()]
		                     : RdpDisplayProfile.AUTOMATIC;
		final String displaySize;
		try
		{
			displaySize = RdpDisplayProfile.toFreeRdpSize(
			    profile, displayWidthInput.getText().toString(),
			    displayHeightInput.getText().toString());
		}
		catch (IllegalArgumentException exception)
		{
			statusView.setText(exception.getMessage());
			return;
		}

		String streamProfile = streamProfileSpinner.getSelectedItemPosition() >= 0
		                           ? getResources().getStringArray(R.array.stream_profile_values)
		                                 [streamProfileSpinner.getSelectedItemPosition()]
		                           : RdpStreamProfile.STANDARD;
		final List<String> streamOptions;
		try
		{
			streamOptions = RdpStreamProfile.getOptions(streamProfile);
		}
		catch (IllegalArgumentException exception)
		{
			statusView.setText(exception.getMessage());
			return;
		}
		List<String> audioOptions = RdpAudioProfile.getOptions(audioEnabledCheckbox.isChecked());
		List<String> reconnectOptions =
		    RdpReconnectProfile.getOptions(autoReconnectCheckbox.isChecked());

		getSharedPreferences(PREFERENCES_NAME, MODE_PRIVATE)
		    .edit()
		    .putString(DISPLAY_PROFILE_KEY, profile)
		    .putString(DISPLAY_WIDTH_KEY, displayWidthInput.getText().toString().trim())
		    .putString(DISPLAY_HEIGHT_KEY, displayHeightInput.getText().toString().trim())
		    .putString(STREAM_PROFILE_KEY, streamProfile)
		    .putBoolean(AUDIO_ENABLED_KEY, audioEnabledCheckbox.isChecked())
		    .putBoolean(AUTO_RECONNECT_KEY, autoReconnectCheckbox.isChecked())
		    .apply();

		Uri.Builder sessionUri = new Uri.Builder()
		                             .scheme("freerdp")
		                             .encodedAuthority(endpoint.getHost() + ":" + endpoint.getPort())
		                             .appendPath("connect")
		                             .appendQueryParameter("sec", "nla");
		if (displaySize != null)
			sessionUri.appendQueryParameter("size", displaySize);
		appendFreeRdpOptions(sessionUri, streamOptions);
		appendFreeRdpOptions(sessionUri, audioOptions);
		appendFreeRdpOptions(sessionUri, reconnectOptions);
		Intent intent = new Intent(this, SessionActivity.class);
		intent.setAction(Intent.ACTION_VIEW);
		intent.setData(sessionUri.build());

		statusView.setText(R.string.connecting);
		startActivity(intent);
	}

	private void appendFreeRdpOptions(Uri.Builder builder, List<String> options)
	{
		for (String option : options)
		{
			int separator = option.indexOf('=');
			builder.appendQueryParameter(option.substring(0, separator),
			                             option.substring(separator + 1));
		}
	}

	private void scanPairingQr()
	{
		ScanOptions options = new ScanOptions();
		options.setDesiredBarcodeFormats(ScanOptions.QR_CODE);
		options.setPrompt(getString(R.string.scan_pairing_qr));
		options.setBeepEnabled(false);
		options.setOrientationLocked(false);
		options.setBarcodeImageEnabled(false);
		qrScanner.launch(options);
	}

	private void promptForPairingCode()
	{
		EditText codeInput = new EditText(this);
		codeInput.setInputType(InputType.TYPE_CLASS_NUMBER);
		codeInput.setFilters(new InputFilter[] { new InputFilter.LengthFilter(6) });
		codeInput.setSingleLine(true);
		codeInput.setHint(R.string.pairing_code_hint);

		new androidx.appcompat.app.AlertDialog.Builder(this)
		    .setTitle(R.string.pairing_code_title)
		    .setMessage(R.string.pairing_code_message)
		    .setView(codeInput)
		    .setNegativeButton(android.R.string.cancel, null)
		    .setPositiveButton(R.string.pair, (dialog, which) -> {
			    String code = codeInput.getText().toString().trim();
			    if (!code.matches("[0-9]{6}"))
			    {
				    statusView.setText(R.string.invalid_pairing_code);
				    return;
			    }
			    pairWithServer(pendingPairingConfig, code);
		    })
		    .show();
	}

	private void pairWithServer(PairingConfig config, String code)
	{
		statusView.setText(R.string.pairing_in_progress);
		controlExecutor.execute(() -> {
			try
			{
				JSONObject response = new PinnedControlClient(config)
				                         .pair(code, getDeviceName());
				JSONObject payload = response.getJSONObject("payload");
				PairedServer server = new PairedServer(
				    config,
				    payload.getString("deviceId"),
				    payload.getString("accessToken"));
				pairingStore.save(server);
				pairedServer = server;
				runOnUiThread(() -> {
					updatePairedServerStatus();
					statusView.setText(R.string.pairing_succeeded);
				});
			}
			catch (Exception exception)
			{
				showControlError(exception);
			}
		});
	}

	private void requestWorkspace(String type)
	{
		PairedServer server = pairedServer;
		if (server == null)
		{
			statusView.setText(R.string.pair_device_first);
			return;
		}

		statusView.setText(R.string.control_request_in_progress);
		controlExecutor.execute(() -> {
			try
			{
				JSONObject response = new PinnedControlClient(server.config)
				                         .send(type, new JSONObject(), server.accessToken);
				JSONObject payload = response.getJSONObject("payload");
				String state = payload.optString("state", "unknown");
				JSONObject endpointJson = payload.optJSONObject("rdpEndpoint");
				RdpEndpoint discoveredEndpoint = endpointJson == null
				                                    ? null
				                                    : RdpEndpoint.parse(
				                                          endpointJson.getString("host"),
				                                          String.valueOf(endpointJson.getInt("port")));
				runOnUiThread(() -> {
					if (discoveredEndpoint != null)
					{
						hostInput.setText(discoveredEndpoint.getHost());
						portInput.setText(String.valueOf(discoveredEndpoint.getPort()));
						statusView.setText(getString(
						    R.string.workspace_state_with_endpoint,
						    state,
						    discoveredEndpoint.toString()));
					}
					else
					{
						statusView.setText(getString(R.string.workspace_state, state));
					}
				});
			}
			catch (Exception exception)
			{
				showControlError(exception);
			}
		});
	}

	private void revokePairing()
	{
		PairedServer server = pairedServer;
		if (server == null)
		{
			statusView.setText(R.string.pair_device_first);
			return;
		}

		statusView.setText(R.string.control_request_in_progress);
		controlExecutor.execute(() -> {
			try
			{
				JSONObject payload = new JSONObject();
				payload.put("deviceId", server.deviceId);
				new PinnedControlClient(server.config).send(
				    "device.revoke", payload, server.accessToken);
				pairingStore.clear();
				pairedServer = null;
				runOnUiThread(() -> {
					updatePairedServerStatus();
					statusView.setText(R.string.pairing_revoked);
				});
			}
			catch (Exception exception)
			{
				showControlError(exception);
			}
		});
	}

	private void updatePairedServerStatus()
	{
		if (pairedServer == null)
			pairedServerView.setText(R.string.not_paired);
		else
			pairedServerView.setText(getString(
			    R.string.paired_to_server,
			    pairedServer.config.host,
			    pairedServer.config.port));
	}

	private void showControlError(Exception exception)
	{
		runOnUiThread(() -> statusView.setText(getString(
		    R.string.control_error, exception.getMessage() == null
		                               ? exception.getClass().getSimpleName()
		                               : exception.getMessage())));
	}

	private String getDeviceName()
	{
		String name = android.os.Build.MODEL == null ? "" : android.os.Build.MODEL.trim();
		if (name.isEmpty())
			return "Android device";
		return name.length() <= 64 ? name : name.substring(0, 64);
	}
}
