A user signs in before anything is shown, and can sign out again. Every page says at the top right who is signed in.

- After signing in, the page that was asked for opens, so a link to an item works for everyone who may see it. It only ever leads to a page of this UI.
- A sign-in is kept when the browser is closed. It ends when it was not used for 14 days.
- Signing out ends it in the API too, not only in this browser.

## When a sign-in ends while a page is open

A box over the page asks for the password. Everything on the page stays as it is, also what was typed. After signing in, the change that was refused is sent again by itself.

"Not now" closes the box. The page then says that the user is no longer signed in, and asks again at the next try.

## What the browser gets

One cookie, encrypted by the server of the UI. Scripts in the page cannot read it, and the token for the API never gets to the browser in a readable form.
