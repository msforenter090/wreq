When wreq can be reached from a network, every request to the web UI and to the API is encrypted (HTTPS).

- A web server in front of both programs has the certificate, and passes the requests on. The programs themselves still answer only on their own computer.
- A request without HTTPS gets no data and no sign-in.
- The cookie of the web UI is only sent with HTTPS.

Until this is built, wreq is for one computer only.

## Open questions

- Is the certificate for a domain, or for the IP address of the server as long as there is no domain?
- Does the API have to be reached from outside? AI agents on other computers need it, the web UI does not.
