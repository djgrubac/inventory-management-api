# Page products on the server (web#8)

## Why

djgrubac/inventory-management-web#8: the web app fetches products, warehouses and categories as soon as it starts. With a lot of data that doesn't hold up. The large seed has about 6,000 products.

What the investigation found:

- **Products is the list that grows.** `GET /api/products` has no paging, and every call adds up stock totals for every product (`GetProductsQueryHandler`). The web loads it once at startup (`InventoryDataContext`), and five places rely on having all of it:
  - the Products page, which filters and pages in the browser
  - the Stock page's product filter
  - the order detail's "add item" box
  - the Dashboard's "Total products" and "Needs attention" counts
  - the Item card, as a fallback for the product name
- **Warehouses and categories are small and bounded,** and most pages use them. Loading them once is fine.
- **The issue's other suspects:**
  - `apiFetch` is not rebuilt. auth0-react 2.30 memoizes `getAccessTokenSilently` and `loginWithRedirect` on a client that never changes.
  - The duplicate requests seen in development come from `<StrictMode>`.
  - Adjusting stock or completing an order reloads the whole product list.
  - Searching users from page 2 or later sends two requests.

The goal: no screen needs the whole product list, and `/api/products` only ever returns a page.

## Approaches

1. **Page products on the server, as stocks and orders already are.** **Picked.** It is the only option that holds up as the catalog grows.
2. **Load the full list only on pages that need it** (web only). Rejected: the Products page would still download every product with its total.
3. **Option 1 plus a caching library such as TanStack Query.** Rejected: it adds a dependency and rewires every page. No caching library is used.

## API

`GET /api/products` takes these query parameters:

| Parameter | Meaning |
|---|---|
| `search` | Case-insensitive match on name or description, using `ToLower().Contains` as in `GetUsersQueryHandler`. |
| `categoryUid` | Only products in this category. |
| `maxStockQuantity` | Only products whose total is at or below this number. |
| `pageNumber` | Default 1, at least 1. |
| `pageSize` | Default 10, from 1 to 100. |

- **Response:** `{ products, pageNumber, pageSize, totalPages, totalCount }`, the same shape as the stocks and orders lists. `ProductDTO` is unchanged.
- **Order:** by name, then Id, so pages are stable.
- **Totals:** `stockQuantity` still counts only the warehouses the caller can read. It is worked out in the same query, for the products on the page only. `maxStockQuantity` filters on that same total.
- **Validator:** in the style of `GetStocksQueryValidator`. `maxStockQuantity` must be 0 or more when given.
- **Breaking change:** the response shape changes. The web is the only client and nothing is deployed, so the API and web land together, API first.

## Web

- **`InventoryDataContext` stops holding products.**
  - New `fetchProducts(query)`, working like `fetchStocks`.
  - Add, edit and delete no longer patch a local list.
  - Adjusting stock and completing an order no longer reload products.
  - Warehouses and categories still load once.
- **Products page:** pages on the server, with the debounced search and the category filter. After a create, edit or delete it fetches the current page again. If a delete empties the last page, it goes back one page.
- **New `ProductPicker`:** an autocomplete that searches the API as you type, 20 results at a time, optionally within a category. Used by the Stock page's product filter (within its category) and the order detail's "add item" box.
- **Dashboard:**
  - "Total products" is the `totalCount` of a one-row page.
  - "Needs attention" is the same with `maxStockQuantity` set to `LOW_STOCK_THRESHOLD`.
- **Item card:** the product name comes from the movements response only.
- **Users and Products search:** go back to page 1 when the debounced search changes, not on each keystroke, so typing sends one request.

## Calls made (open to correction)

- **Warehouses and categories keep loading at startup.** Warehouses are used on 6 of 8 pages, and both lists stay small.
- **The dashboard counts reuse one-row pages,** following the pending-orders count, instead of a new summary endpoint.
- **"Needs attention" keeps today's rule:** a total of 10 or less over the warehouses the user can read. The threshold stays in the web. #23 (min/max per item) will replace it.
- **No index on `Products.Name`.** At about 6,000 products, sorting by name is cheap, and `Contains` search can't use a b-tree index anyway.
- **Item card with an invalid date range in the URL:** nothing loads, so the product name stays blank until a valid range is chosen.
- **The picker, before anything is typed,** shows the first 20 products by name.

## Not in scope

- Caching libraries, or any new npm dependency.
- `<StrictMode>`, which is development-only and stays.
- Summary endpoints.
- The Item card's two-request "last movement before" hint.
- Re-renders after each auth0 token call.
