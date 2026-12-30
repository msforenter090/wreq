The UI answers only requests that address it as `localhost` or `127.0.0.1`.

A request with another host name gets the answer 400. This also stops a web page of someone else from using the UI through a host name that points to this computer.

It ends when the UI is served over HTTPS. Without that, passwords could be read on their way through a network.
