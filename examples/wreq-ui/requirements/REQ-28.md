Item types, fields and links come from the workflow of the project, and so does the way from one status to the next. The UI works for a workflow it has never seen.

The four statuses are the same in every workflow. So the UI can treat `draft` and `obsolete` in a special way.

One exception makes the UI easier to read: the link type `derivesFrom` has words of its own, such as *Derived from*. All other link types are shown with the words of their name: `suspectOnChange` would become *Suspect on change*.
