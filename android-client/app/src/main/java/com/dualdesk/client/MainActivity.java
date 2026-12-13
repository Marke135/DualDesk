package com.dualdesk.client;

import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Button;
import android.widget.EditText;
import android.widget.TextView;

import androidx.appcompat.app.AppCompatActivity;

import com.freerdp.freerdpcore.presentation.SessionActivity;

public final class MainActivity extends AppCompatActivity
{
	private EditText hostInput;
	private EditText portInput;
	private TextView statusView;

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
}
