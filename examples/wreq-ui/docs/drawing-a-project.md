The map and the 3D view draw the same items and links in two ways. Both decide *what* to draw in plain C# classes, which tests can reach, and leave only the drawing itself to the browser.

| | Map | 3D view |
|---|---|---|
| Decides what to draw | `Map/MapLayout.cs` | `Graph/GraphData.cs` |
| Draws | `MapView.razor`, with HTML and SVG | `GraphView.razor.js`, with WebGL |
| Places the items | The browser, with the styles in `app.css` | The library, with forces between the dots |

## Columns

The column of an item type is the longest way from it to a type that links to nothing. Such a type is in column 0, and one that links to it in column 1:

```
column 0        column 1                  column 2
Requirement <── Acceptance criterion <── Behavioral test
            <── Screen
```

So all lines between two types lead to the left, also when a type links to several others. Links within one item type do not count.

If the link types form a circle, one of them cannot lead to the left. Links that every item needs count first, then those that lead to a type that is earlier in the workflow file. A link that would close the circle does not count. Among the types on top its arrow points to the right, and at an item a label names its target.

## The map

1. The item types that take part in links are placed on top. This is `TypeDiagram`, and the only part that is placed to the pixel.
2. Items that link to nothing in an earlier column are grouped by path. A path whose items are all beside others has no row.
3. An open item has the items that link to it on its right.
4. Items that derive from each other are indented like a tree, and get no arrows.
5. During a search, only the items that were found and those that lead to their places are there (`ProjectMap.Only`).

Where an item belongs is decided once, when the project was read (`ProjectMap`). What is open is kept in `MapState`. From both, `MapLayout` says after every click again what there is to draw. That is simple, and fast enough for a few hundred items.

The height of a box follows from its title, which only the browser knows. So the lines are borders in the styles: each item draws the piece that leads to it.

## The 3D view

The project is a tree with some additional links:

- **branch** holds the tree together: project to path, path to item. It is no link of the project.
- **tree** is the link that places an item under another one.
- **cross** is every other link, drawn as a curve.

An item can be placed only once, so its first link decides where. The rest are cross links. In a circle of links, the first one that does not close it decides.

`GraphData` also says which dots stay bright during a search or at a selected item. The script gets no texts but the names. It calculates all places before it shows anything, so the same project always looks the same, and nothing has to move for that.

The names beside the dots are part of the page and not of the picture. So the keyboard and a screen reader reach them, and the script only moves them to their dots.

The library is [3d-force-graph](https://github.com/vasturiano/3d-force-graph), which contains three.js. It is loaded when the view is opened, because it is larger than everything else together.

## Colors

Colors are variables in `app.css`, each with a light and a dark value. The 3D view is always dark, because thin lines and small dots can be told apart better on it.
