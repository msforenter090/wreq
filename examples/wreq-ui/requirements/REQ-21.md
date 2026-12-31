Before an item is saved that has left its initial status, the form says which version saving creates, and how many links it turns suspect.

> This item is approved. Changing its fields creates version 3 as draft and flags 1 link to it as suspect. Changing only the path does not.

Links that are suspect already are not counted. A version that has never left its initial status shows nothing, because saving overwrites it. An item that was approved and set back to `draft` does show it, because its next change creates a version.
