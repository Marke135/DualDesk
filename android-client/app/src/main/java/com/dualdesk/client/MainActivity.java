package com.dualdesk.client;

import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.widget.Button;
import android.widget.EditText;
import android.widget.TextView;

import androidx.annotation.NonNull;
import androidx.appcompat.app.AppCompatActivity;

import com.freerdp.freerdpcore.presentation.SessionActivity;

public final class MainActivity extends AppCompatActivity
{
	private static final int REQUEST_LOCAL_NETWORK = 1001;
	private static final String LOCAL_NETWORK_PERMISSION =
	    "android.permission.ACCESS_LOCAL_NETWORK";

	private EditText hostInput;
	private EditText portInput;
	private TextView statusView;
	private RdpEndpoint pendingEndpoint;

	@Override
	protected void onCreate(Bundle savedInstanceState)
	{
		super.onCreate(savedInstanceState);
		setContentView(R.layout.activity_main);

		hostInput = findViewById(R.id.host_input);
		portInput = findViewById(R.id.port_input);
		statusView = findViewById(R.id.status_text);
		Button connectButton = findViewById(R.id.connect_button);
		connectButton.setOnClickListener(view -> connect());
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

		if (Build.VERSION.SDK_INT >= 37 &&
		    checkSelfPermission(LOCAL_NETWORK_PERMISSION) != PackageManager.PERMISSION_GRANTED)
		{
			pendingEndpoint = endpoint;
			requestPermissions(new String[] { LOCAL_NETWORK_PERMISSION }, REQUEST_LOCAL_NETWORK);
			return;
		}

		openSession(endpoint);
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

	@Override
	public void onRequestPermissionsResult(int requestCode, @NonNull String[] permissions,
	                                       @NonNull int[] grantResults)
	{
		super.onRequestPermissionsResult(requestCode, permissions, grantResults);
		if (requestCode != REQUEST_LOCAL_NETWORK)
			return;

		RdpEndpoint endpoint = pendingEndpoint;
		pendingEndpoint = null;
		if (endpoint == null)
			return;

		if (grantResults.length > 0 && grantResults[0] == PackageManager.PERMISSION_GRANTED)
			openSession(endpoint);
		else
			statusView.setText(R.string.local_network_permission_denied);
	}
}
