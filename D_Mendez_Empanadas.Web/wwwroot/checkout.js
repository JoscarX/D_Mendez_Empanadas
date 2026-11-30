import { api, bind, customer, href, json, layout, linesTable, navigationLinks, notice, readCart, refresh, saveCart, state, totals } from "./ui.js";

export async function checkout(review) {
    state.catalog = await api("catalog");
    if (review) await customer();
    let quote;
    let generation = 0;
    let busy = false;
    const options = '<option value="Pickup">Retiro en tienda</option><option value="Delivery">Entrega a domicilio</option>';
    layout(review ? "Resumen del pedido" : "Tu carrito",
        '<div class="columns"><section class="panel" id="cart-lines"></section><form class="panel" id="checkout-form">' +
        '<label class="field">Modalidad<select class="form-select" name="fulfillment">' + options + '</select></label>' +
        (review ? paymentFields(state.catalog) : "") +
        '<section id="cart-totals" aria-label="Totales"></section>' +
        (review ? '<button class="btn btn-primary" id="confirm" type="submit" disabled>Confirmar pedido</button>' :
            '<a class="btn btn-primary" id="checkout-link" href="?view=checkout" hidden>Revisar pedido</a>') + '</form></div>');

    const form = document.querySelector("#checkout-form");
    form.elements.fulfillment.value = sessionStorage.getItem("mendez.fulfillment") === "Delivery" ? "Delivery" : "Pickup";

    function updateOptions() {
        if (!review) return;
        const addressNeeded = form.elements.fulfillment.value === "Delivery";
        document.querySelector("#address-field").hidden = !addressNeeded;
        form.elements.address.required = addressNeeded;
        const test = document.querySelector("#test-field");
        if (test) test.hidden = form.elements.payment.value !== "Online";
    }

    function draw(next) {
        quote = next;
        const lines = document.querySelector("#cart-lines");
        if (!lines.contains(document.activeElement) || document.activeElement.dataset.quantity === undefined) {
            lines.innerHTML = next.lines.length ? linesTable(next.lines, !review) :
                '<p>El carrito está vacío. <a href="/">Ver menú</a></p>';
        }
        document.querySelector("#cart-totals").innerHTML = totals(next) +
            (state.catalog.demoDeliveryFee && next.deliveryFee > 0 ? "<p>Tarifa local de demostración.</p>" : "");
        if (review) document.querySelector("#confirm").disabled = busy || !next.lines.length;
        else document.querySelector("#checkout-link").hidden = !next.lines.length;
    }

    const cartInput = () => ({ items: state.cart, fulfillment: form.elements.fulfillment.value });

    async function update() {
        if (busy) return;
        const request = ++generation;
        const next = await api("checkout/quote", json("POST", cartInput()));
        if (request !== generation) return;
        if (quote?.revision !== next.revision) {
            if (review && quote && (quote.total !== next.total || quote.discount !== next.discount))
                notice("El resumen cambió. Revisa el nuevo importe antes de confirmar.");
            draw(next);
        }
    }

    bind("#cart-lines", "change", async event => {
        const id = Number(event.target.dataset.quantity);
        if (!id) return;
        const item = state.cart.find(entry => entry.productId === id);
        const quantity = Number(event.target.value);
        if (!Number.isInteger(quantity) || quantity < 1 || quantity > 99) {
            event.target.value = item.quantity;
            throw new Error("Ingresa una cantidad entre 1 y 99.");
        }
        item.quantity = quantity;
        event.target.blur();
        saveCart();
        await update();
    });

    bind("#cart-lines", "click", async event => {
        const id = Number(event.target.dataset.remove);
        if (!id) return;
        state.cart = state.cart.filter(item => item.productId !== id);
        saveCart();
        await update();
    });

    bind("#checkout-form", "change", async event => {
        sessionStorage.setItem("mendez.fulfillment", form.elements.fulfillment.value);
        updateOptions();
        if (event.target === form.elements.fulfillment) await update();
    });

    bind("#checkout-form", "submit", async event => {
        event.preventDefault();
        if (!review || busy || !quote?.lines.length) return;
        const payload = {
            cart: cartInput(), revision: quote.revision, address: form.elements.address.value,
            payment: form.elements.payment.value, developmentOutcome: form.elements.payment.value === "Online"
                ? form.elements.outcome?.value ?? null : null
        };
        busy = true;
        generation++;
        document.querySelector("#confirm").disabled = true;
        const cartRevision = localStorage.getItem("mendez.cartRevision");
        try {
            const requestId = await confirmationId(cartRevision, payload);
            const order = await api("checkout/confirm", json("POST", { ...payload, requestId }));
            if (cartRevision === localStorage.getItem("mendez.cartRevision")) {
                state.cart = [];
                saveCart();
            }
            location.href = href("confirmed", order.id);
        } catch (error) {
            if (error.quote) draw(error.quote);
            throw error;
        } finally {
            busy = false;
            document.querySelector("#confirm").disabled = !quote?.lines.length;
        }
    });

    window.addEventListener("storage", event => {
        if (event.key === "mendez.cart" && !busy) {
            state.cart = readCart();
            navigationLinks();
            update().catch(error => notice(error.message));
        }
    });

    updateOptions();
    await update();
    refresh(update);
}

async function confirmationId(cartRevision, payload) {
    const key = JSON.stringify({ cartRevision, ...payload, developmentOutcome: null });
    const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(key)));
    const hex = Array.from(digest.slice(0, 16), byte => byte.toString(16).padStart(2, "0")).join("");
    return [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join("-");
}

function paymentFields(catalog) {
    const onlineLabel = catalog.testPayment ? "Pago en línea de prueba" :
        catalog.onlineAvailable ? "Pago en línea" : "Pago en línea no disponible";
    return '<label class="field" id="address-field" hidden>Dirección<input class="form-control" name="address" maxlength="250" autocomplete="street-address"></label>' +
        '<label class="field">Método de pago<select class="form-select" name="payment"><option value="OnReceipt">Pago al recibir</option>' +
        '<option value="Online"' + (catalog.onlineAvailable ? "" : " disabled") + '>' + onlineLabel + '</option></select></label>' +
        (catalog.testPayment ? '<label class="field" id="test-field" hidden>Resultado del pago de prueba' +
        '<select class="form-select" name="outcome"><option value="Approved">Exitoso</option><option value="Declined">Rechazado</option>' +
        '<option value="Pending">Pendiente</option></select></label>' : "");
}
