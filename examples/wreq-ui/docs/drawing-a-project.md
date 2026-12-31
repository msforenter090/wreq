The map and the 3D view draw the same items and links in two ways. Both decide *what* to draw in plain C# classes, which tests can reach, and leave only the drawing itself to the browser.

| | Map | 3D view |
|---|---|---|
| Decides what to draw | `Map/MapLayout.cs` | `Graph/GraphData.cs` |
| Draws | `MapView.razor`, with HTML and SVG | `GraphView.razor.js`, with WebGL |
| Places the items | `MapLayout`, to the pixel | The library, with forces between the dots |

## Columns

The column of an item type is its distance from the start of the chain. A type that links to nothing is in column 0, and one that links to it in column 1:

```
column 0        column 1                  column 2
Requirement <── Acceptance criterion <── Behavioral test
            <── Screen
```

Links within one item type do not count. If the link types form a circle, a type that was already visited is skipped.

## The map

1. The item types that take part in links are placed on top.
2. Items that link to nothing in an earlier column are grouped by path.
3. An open item has the items that link to it on its right.
4. Items that derive from each other are indented like a tree, and get no arrows.

What is open is kept in `MapState`, apart from the layout. After every click the whole layout is computed again. That is simple, and fast enough for a few hundred items.

## The 3D view

The project is a tree with some additional links:

- **branch** holds the tree together: project to path, path to item. It is no link of the project.
- **tree** is the link that places an item under another one.
- **cross** is every other link, drawn as a curve.

An item can be placed only once, so its first link decides where. The rest are cross links.

## Colors

Colors are variables in `app.css`, each with a light and a dark value. The 3D view is always dark, because its lines glow.
