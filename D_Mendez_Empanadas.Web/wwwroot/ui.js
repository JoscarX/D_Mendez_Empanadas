const content = document.querySelector("#content");
const navigation = document.querySelector("#navigation");
const parameters = new URLSearchParams(location.search);
const labels = {
    Received: "Recibido", Preparing: "En preparación", OnTheWay: "En camino", Delivered: "Entregado",
    Pickup: "Retiro en tienda", Delivery: "Entrega a domicilio", OnReceipt: "Pago al recibir",
    Online: "Pago en línea", Percentage: "Porcentaje", Fixed: "Monto fijo",
    Active: "Activa", Inactive: "Inactiva", Expired: "Vencida", Scheduled: "Programada"
};
export const money = value => new Intl.NumberFormat("es-DO", {
    style: "currency", currency: state.catalog?.currency ?? "DOP"
}).format(value);
export const href = (view, id) => "?view=" + view + (id ? "&id=" + encodeURIComponent(id) : "");
export const escape = value => String(value ?? "").replace(/[&<>"']/g, char =>
    ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char]);
export const label = value => escape(labels[value] ?? value);
export const json = (method, body) => ({ method, body: JSON.stringify(body) });
export const id = parameters.get("id");
export const view = parameters.get("view") || "menu";
export const state = { session: null, catalog: null, cart: readCart() };

export function readCart() {
    try { return JSON.parse(localStorage.getItem("mendez.cart")) ?? []; }
    catch { return []; }
}

export function saveCart() {
    localStorage.setItem("mendez.cart", JSON.stringify(state.cart));
    localStorage.setItem("mendez.cartRevision", crypto.randomUUID());
    navigationLinks();
}

export async function api(path, options = {}) {
    const headers = { Accept: "application/json" };
    if (options.body) headers["Content-Type"] = "application/json";
    if (options.method) headers["X-CSRF-TOKEN"] = state.session?.token || "";
    const response = await fetch("/api/" + path, { ...options, headers, cache: "no-store" });
    if (response.status === 204) return null;
    const data = response.headers.get("content-type")?.includes("json") ? await response.json() : null;
    if (!response.ok) {
        const validation = Object.values(data?.errors ?? {}).flat()[0];
        const error = new Error(data?.detail || data?.message || validation ||
            ({ 401: "Inicia sesión para continuar.", 403: "Acceso restringido.", 404: "No encontramos ese registro.",
                429: "Demasiados intentos. Espera unos minutos." })[response.status] || "No se pudo completar la operación.");
        error.quote = data?.quote;
        throw error;
    }
    return data;
}

export function layout(title, body) {
    document.title = title + " · D. Méndez Empanadas";
    content.innerHTML = '<h1>' + escape(title) + '</h1><div id="notice" class="notice" role="status"></div>' + body;
}

export function notice(message) {
    const region = document.querySelector("#notice");
    if (region) region.textContent = message;
}

export function bind(selector, event, handler) {
    document.querySelector(selector)?.addEventListener(event, async action => {
        try { await handler(action); }
        catch (error) { notice(error.message); }
    });
}

export async function customer() {
    if (!state.session.role) {
        await api("session/customer", { method: "POST" });
        state.session = await api("session");
        navigationLinks();
    }
    if (state.session.role !== "Customer") throw new Error("Abre la tienda en otra sesión para comprar como cliente.");
}

export function navigationLinks() {
    const count = state.cart.reduce((total, item) => total + item.quantity, 0);
    navigation.innerHTML = state.session?.role === "Administrator"
        ? '<a href="/">Menú</a><a href="?view=promotions">Promociones</a><a href="?view=admin-orders">Pedidos</a><button id="logout" type="button">Salir</button>'
        : '<a href="/">Menú</a><a href="?view=cart">Carrito (' + count + ')</a><a href="?view=orders">Mis pedidos</a>' +
          '<a href="?view=notifications">Notificaciones</a><a href="?view=login">Administración</a>';
    bind("#logout", "click", async () => {
        await api("session/logout", { method: "POST" });
        location.href = "/";
    });
}

export function date(value) {
    return new Intl.DateTimeFormat("es-DO", {
        dateStyle: "medium", timeStyle: "short", timeZone: state.catalog?.timeZone || "America/Santo_Domingo"
    }).format(new Date(value));
}

export const discountText = promotion => promotion.type === "Percentage" ? promotion.value + "%" : money(promotion.value);

export function refresh(action) {
    const run = () => {
        if (!document.hidden) action().catch(error => notice(error.message));
    };
    setInterval(run, 5000);
    window.addEventListener("focus", run);
}

export function linesTable(lines, editable = false) {
    return '<div class="table-responsive"><table class="table' + (editable ? " cart-table" : "") + '"><thead><tr><th>Producto</th><th>Cantidad</th><th>Precio</th><th>Subtotal</th>' +
        (editable ? '<th>Acción</th>' : "") + '</tr></thead><tbody>' + lines.map(line =>
            '<tr><td>' + escape(line.name) + '</td><td data-label="Cantidad">' + (editable
                ? '<input class="form-control quantity" type="number" min="1" max="99" value="' + line.quantity +
                  '" aria-label="Cantidad de ' + escape(line.name) + '" data-quantity="' + line.productId + '">'
                : line.quantity) + '</td><td data-label="Precio">' + money(line.unitPrice) + '</td><td data-label="Subtotal">' + money(line.subtotal) + '</td>' +
            (editable ? '<td><button class="btn btn-outline-secondary" type="button" data-remove="' + line.productId +
                '" aria-label="Quitar ' + escape(line.name) + '">Quitar</button></td>' : "") + '</tr>').join("") + '</tbody></table></div>';
}

export function totals(quote) {
    return '<dl class="totals"><div><dt>Subtotal</dt><dd>' + money(quote.subtotal) + '</dd></div>' +
        quote.discounts.map(item => '<div><dt>' + escape(item.name) + '</dt><dd>−' + money(item.amount) + '</dd></div>').join("") +
        '<div><dt>Descuento total</dt><dd>' + money(quote.discount) + '</dd></div><div><dt>Entrega</dt><dd>' +
        money(quote.deliveryFee) + '</dd></div><div class="grand"><dt>Total</dt><dd>' + money(quote.total) + '</dd></div></dl>';
}
