When the API does not answer, the page says so and the request can be tried again. When the server of the UI itself stops, a box says so, and the page continues by itself once the server is back.

| Situation | The page |
|---|---|
| The API does not run | Says so, with a button to try again |
| The API needs more than 15 seconds | Says that it did not answer in time |
| The server of the UI stops | Shows a box, and tries again by itself |
| It was started again | Loads itself again |
