package com.dualdesk.client;

import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Bundle;
import android.view.View;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.Spinner;
import android.widget.TextView;

import androidx.appcompat.app.AppCompatActivity;

import com.freerdp.freerdpcore.presentation.SessionActivity;

import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

public final class MainActivity extends AppCompatActivity
{
	private static final String PREFERENCES_NAME = "dualdesk_client";
	private static final String SAVED_ENDPOINTS_KEY = "saved_rdp_endpoints";

	private EditText hostInput;
	private EditText portInput;
	private TextView statusView;
	private Spinner savedEndpointsSpinner;
	private ArrayAdapter<RdpEndpoint> savedEndpointsAdapter;

	@Override
	protected void onCreate(Bundle savedInstanceState)
	{
		super.onCreate(savedInstanceState);
		setContentView(R.layout.activity_main);

		hostInput = findViewById(R.id.host_input);
		portInput = findViewById(R.id.port_input);
		statusView = findViewById(R.id.status_text);
		savedEndpointsSpinner = findViewById(R.id.saved_endpoints_spinner);
		savedEndpointsAdapter = new ArrayAdapter<>(this,
		        R.layout.saved_endpoint_spinner_item, new ArrayList<>());
		savedEndpointsAdapter.setDropDownViewResource(R.layout.saved_endpoint_dropdown_item);
		savedEndpointsSpinner.setAdapter(savedEndpointsAdapter);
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
		loadSavedComputers();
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
		Uri sessionUri = new Uri.Builder()
		                     .scheme("freerdp")
		                     .encodedAuthority(endpoint.getHost() + ":" + endpoint.getPort())
		                     .appendPath("connect")
		                     .appendQueryParameter("sec", "nla")
		                     .build();
		Intent intent = new Intent(this, SessionActivity.class);
		intent.setAction(Intent.ACTION_VIEW);
		intent.setData(sessionUri);

		statusView.setText(R.string.connecting);
		startActivity(intent);
	}
}
