In the Development environment the API serves an OpenAPI document and Swagger UI.

- Swagger UI: `/swagger`
- OpenAPI document: `/openapi/v1.json`

Both are made from the code, so they cannot be out of date. Outside of the Development environment they are not served.

Both can be opened without a token. Trying out an address in Swagger UI needs one, like every other request.
