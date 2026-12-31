Only programs on the same computer may use wreq: the API, and with it the MCP server, answers only requests that are addressed to `localhost`, `127.0.0.1` or `[::1]`.

It is not enough that the API listens only on the own computer. A website can let its own name point to this computer, and then reach the API through the browser of whoever visits it. Such a request still carries the name of the website, so it can be told apart and refused.

Signing in does not replace this. Without HTTPS, passwords and tokens could be read on their way through a network.

Whoever runs wreq elsewhere has to set the host names it answers to (`AllowedHosts`), and to put HTTPS in front of it.
