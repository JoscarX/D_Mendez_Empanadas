import { api, bind, customer, date, discountText, escape, href, id, json, label, layout, linesTable,
    money, navigationLinks, notice, readCart, refresh, saveCart, state, totals, view } from "./ui.js";
import { checkout } from "./checkout.js";
import { login, promotions } from "./promotions.js";

async function menu() {
    layout("Menú de empanadas", '<div id="menu"></div>');
    const draw = async () => {
        state.catalog = await api("catalog");
        const groups = state.catalog.categories.map(category => {
            const products = state.catalog.products.filter(product => product.categoryId === category.id);
            return '<section class="menu-section"><h2>' + escape(category.name) + '</h2><div class="grid">' +
                products.map(product => {
                    const applicable = state.catalog.promotions.filter(promotion =>
                        promotion.productIds.includes(product.id) || promotion.categoryIds.includes(category.id));
                    return '<article class="panel product"><div><h3>' + escape(product.name) + '</h3><p>' +
                        escape(product.description) + '</p>' + applicable.map(promotion =>
                            '<span class="tag" title="' + escape(promotion.description) + '">' +
                            escape(promotion.name) + ' · ' + discountText(promotion) + '</span>').join("") +
                        '</div><div class="row-between"><strong>' + money(product.price) +
                        '</strong><button class="btn btn-primary" type="button" data-product="' + product.id +
                        '" aria-label="Agregar ' + escape(product.name) + '">Agregar</button></div></article>';
                }).join("") + '</div></section>';
        }).join("");
        const target = document.querySelector("#menu");
        const markup = (state.catalog.demoCatalog ? '<p class="notice">Catálogo de demostración</p>' : "") +
            (groups || '<p>No hay productos disponibles.</p>');
        if (target.innerHTML !== markup) target.innerHTML = markup;
    };

    let latestCart = 0;
    bind("#menu", "click", async event => {
        const button = event.target.closest("[data-product]");
        if (!button) return;
        state.cart = readCart();
        const productId = Number(button.dataset.product);
        const item = state.cart.find(entry => entry.productId === productId);
        if (item?.quantity === 99) throw new Error("La cantidad máxima por producto es 99.");
        if (item) item.quantity++;
        else state.cart.push({ productId, quantity: 1 });
        saveCart();
        notice("Producto agregado al carrito.");
        const version = ++latestCart;
        const fulfillment = sessionStorage.getItem("mendez.fulfillment") === "Delivery" ? "Delivery" : "Pickup";
        const quote = await api("checkout/quote", json("POST", { items: state.cart, fulfillment }));
        if (version === latestCart) notice("Producto agregado. Total del carrito " + money(quote.total) + ".");
    });
    await draw();
    refresh(draw);
}

function summary(order) {
    return '<dl><dt>Número de pedido</dt><dd class="order-number">' + escape(order.id) + '</dd><dt>Modalidad</dt><dd>' +
        label(order.fulfillment) + '</dd>' + (order.address ? '<dt>Dirección</dt><dd>' + escape(order.address) + '</dd>' : "") +
        '<dt>Método de pago</dt><dd>' + (order.testPayment ? 'Pago en línea de prueba' : label(order.payment)) + '</dd><dt>Estado</dt><dd>' + label(order.status) + '</dd></dl>';
}

function timeline(order) {
    return '<ol class="timeline">' + order.timeline.map(step => {
        const stage = !step.at ? "pending" : step.status === order.status ? "current" : "complete";
        return '<li class="' + stage + '"' + (stage === "pending" ? ' aria-disabled="true"' :
            stage === "current" ? ' aria-current="step"' : "") + '><strong>' + label(step.status) + '</strong><br>' +
            (step.at ? '<time datetime="' + escape(step.at) + '">' + date(step.at) + '</time>' : "Pendiente") + '</li>';
    }).join("") + '</ol>';
}

async function orderDetail(admin, confirmed) {
    state.catalog = await api("catalog");
    if (!admin) await customer();
    const route = (admin ? "admin/" : "") + "orders/" + encodeURIComponent(id);
    const draw = order => {
        layout(confirmed ? "Pedido confirmado" : admin ? "Detalle del pedido" : "Seguimiento del pedido",
            '<div class="columns"><section class="panel">' + summary(order) + linesTable(order.lines) + totals(order) + '</section>' +
            '<section class="panel"><h2>Progreso del pedido</h2>' + timeline(order) +
            (confirmed ? '<a class="btn btn-primary" href="' + href("track", order.id) + '">Ver seguimiento</a>' : "") +
            (admin && order.nextStatus ? '<button type="button" id="advance" class="btn btn-primary">Avanzar a ' +
                label(order.nextStatus) + '</button>' : "") + '</section></div>');
        bind("#advance", "click", async event => {
            event.target.disabled = true;
            try { draw(await api(route + "/status", json("PATCH", { status: order.nextStatus }))); }
            catch (error) { draw(await api(route)); throw error; }
        });
    };
    const order = await api(route);
    draw(order);
    let current = order.status;
    if (!admin && !confirmed) refresh(async () => {
        const next = await api(route);
        if (next.status !== current) { current = next.status; draw(next); }
    });
}

async function ordersList(admin) {
    state.catalog = await api("catalog");
    if (!admin) await customer();
    const orders = await api((admin ? "admin/" : "") + "orders");
    layout(admin ? "Pedidos" : "Mis pedidos", '<section class="panel">' + (orders.length
        ? '<div class="table-responsive"><table class="table"><thead><tr><th>Fecha</th><th>Modalidad</th><th>Estado</th><th>Total</th><th>Acción</th></tr></thead><tbody>' +
            orders.map(order => '<tr><td>' + date(order.createdAt) + '</td><td>' + label(order.fulfillment) + '</td><td>' +
                label(order.status) + '</td><td>' + money(order.total) + '</td><td><a href="' +
                href(admin ? "admin-order" : "track", order.id) + '">Ver pedido</a></td></tr>').join("") + '</tbody></table></div>'
        : '<p>Aún no hay pedidos.</p>') + '</section>');
}

async function notifications() {
    await customer();
    state.catalog = await api("catalog");
    layout("Notificaciones", '<section class="panel" id="notifications"></section>');
    const draw = async () => {
        const messages = await api("orders/notifications");
        const target = document.querySelector("#notifications");
        const markup = messages.length ? '<ul class="timeline">' + messages.map(message =>
            '<li><a href="' + href("track", message.orderId) + '">Pedido · ' + label(message.status) +
            '</a><br><time datetime="' + escape(message.at) + '">' + date(message.at) + '</time></li>').join("") +
            '</ul>' : '<p>Aún no hay notificaciones.</p>';
        if (target.innerHTML !== markup) target.innerHTML = markup;
    };
    await draw();
    refresh(draw);
}

async function start() {
    const adminView = ["login", "promotions", "admin-orders", "admin-order"].includes(view);
    state.session = await api(adminView ? "session?scope=admin" : "session");
    navigationLinks();
    if (["promotions", "admin-orders", "admin-order"].includes(view) && state.session.role !== "Administrator") {
        login();
        return;
    }
    const screens = {
        menu, cart: () => checkout(false), checkout: () => checkout(true), login, promotions,
        confirmed: () => orderDetail(false, true), track: () => orderDetail(false, false),
        "admin-order": () => orderDetail(true, false), "admin-orders": () => ordersList(true),
        orders: () => ordersList(false), notifications
    };
    await (Object.hasOwn(screens, view) ? screens[view] : menu)();
}

start().catch(error => {
    layout("D. Méndez Empanadas", '<a href="/">Volver al menú</a>');
    notice(error.message);
});
