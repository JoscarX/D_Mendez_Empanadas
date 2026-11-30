import { api, bind, date, discountText, escape, href, json, label, layout, notice, state } from "./ui.js";

export function login() {
    if (state.session.role === "Administrator") {
        location.replace(href("promotions"));
        return;
    }
    layout("Administración", '<form id="login-form" class="panel narrow"><label class="field">Usuario' +
        '<input name="name" class="form-control" autocomplete="username" maxlength="100" required></label>' +
        '<label class="field">Contraseña<input name="password" type="password" class="form-control" autocomplete="current-password" maxlength="256" required></label>' +
        '<button class="btn btn-primary" type="submit">Ingresar</button></form>');
    bind("#login-form", "submit", async event => {
        event.preventDefault();
        await api("session/administrator", json("POST", Object.fromEntries(new FormData(event.target))));
        location.href = href("promotions");
    });
}

function localInput(utc) {
    if (!utc) return "";
    const value = new Date(utc);
    return new Date(value.getTime() - value.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
}

function scopes(elements, name, selected) {
    return elements.map(element => '<label><input type="checkbox" name="' + name +
        '" value="' + element.id + '"' + (selected?.includes(element.id) ? " checked" : "") +
        '> ' + escape(element.name) + '</label>').join("");
}

export async function promotions() {
    state.catalog = await api("catalog");
    layout("Promociones", '<button id="new-promotion" type="button" class="btn btn-primary">Nueva promoción</button>' +
        '<section id="promotion-editor" class="panel" hidden></section><section class="panel" id="promotion-list"></section>');
    let entries;
    const list = document.querySelector("#promotion-list");
    const editor = document.querySelector("#promotion-editor");

    async function draw() {
        entries = await api("admin/promotions");
        list.innerHTML = entries.length ? '<div class="table-responsive"><table class="table"><thead><tr><th>Nombre</th><th>Tipo</th><th>Valor</th>' +
            '<th>Inicio</th><th>Fin</th><th>Estado</th><th>Acciones</th></tr></thead><tbody>' + entries.map(entry =>
                '<tr><td>' + escape(entry.name) + '</td><td>' + label(entry.type) + '</td><td>' + discountText(entry) +
                '</td><td>' + date(entry.startsAt) + '</td><td>' + date(entry.endsAt) +
                '</td><td><span class="tag">' + label(entry.status) + '</span></td><td><div class="row-between">' +
                '<button class="btn btn-outline-secondary" type="button" data-edit="' + entry.id + '">Editar</button>' +
                (entry.status === "Expired" ? "" : '<button class="btn btn-outline-secondary" type="button" data-toggle="' + entry.id +
                    '">' + (entry.enabled ? "Desactivar" : "Activar") + '</button>') + '</div></td></tr>').join("") +
            '</tbody></table></div>' : '<p>Aún no hay promociones.</p>';
    }

    function show(entry) {
        editor.hidden = false;
        editor.innerHTML = '<h2>' + (entry ? "Editar promoción" : "Crear promoción") + '</h2><form id="promotion-form">' +
            '<div class="grid"><div><label class="field">Nombre<input class="form-control" name="name" maxlength="100" required value="' +
            escape(entry?.name) + '"></label><label class="field">Descripción<textarea class="form-control" name="description" maxlength="500">' +
            escape(entry?.description) + '</textarea></label><label class="field">Tipo de descuento<select class="form-select" name="type">' +
            '<option value="Percentage">Porcentaje</option><option value="Fixed">Monto fijo</option></select></label>' +
            '<label class="field">Valor<input class="form-control" name="value" type="number" min="0.01" step="0.01" required value="' +
            escape(entry?.value) + '"></label></div><div><label class="field">Inicio (hora local)<input class="form-control" name="startsAt" type="datetime-local" required value="' +
            localInput(entry?.startsAt) + '"></label><label class="field">Finalización (hora local)<input class="form-control" name="endsAt" type="datetime-local" required value="' +
            localInput(entry?.endsAt) + '"></label><fieldset><legend>Productos</legend>' + scopes(state.catalog.products, "productIds", entry?.productIds) +
            '</fieldset><fieldset><legend>Categorías</legend>' + scopes(state.catalog.categories, "categoryIds", entry?.categoryIds) +
            '</fieldset></div></div><div class="actions"><button class="btn btn-primary" type="submit">Guardar</button>' +
            '<button class="btn btn-outline-secondary" id="cancel-promotion" type="button">Cancelar</button></div><p id="promotion-error" class="notice" role="alert"></p></form>';
        const form = document.querySelector("#promotion-form");
        form.elements.type.value = entry?.type ?? "Percentage";
        form.elements.name.focus();
        bind("#cancel-promotion", "click", () => { editor.hidden = true; document.querySelector("#new-promotion").focus(); });
        bind("#promotion-form", "submit", async event => {
            event.preventDefault();
            const data = new FormData(form);
            const body = Object.fromEntries(data);
            body.startsAt = new Date(body.startsAt).toISOString();
            body.endsAt = new Date(body.endsAt).toISOString();
            body.value = Number(body.value);
            body.productIds = data.getAll("productIds").map(Number);
            body.categoryIds = data.getAll("categoryIds").map(Number);
            const button = form.querySelector("[type=submit]");
            button.disabled = true;
            try {
                await api("admin/promotions" + (entry ? "/" + entry.id : ""), json(entry ? "PUT" : "POST", body));
                editor.hidden = true;
                notice("Promoción guardada.");
                await draw();
            } catch (error) {
                document.querySelector("#promotion-error").textContent = error.message;
            } finally {
                button.disabled = false;
            }
        });
    }

    bind("#new-promotion", "click", () => show());
    bind("#promotion-list", "click", async event => {
        const button = event.target.closest("button");
        if (!button) return;
        const entry = entries.find(item => item.id === (button.dataset.edit || button.dataset.toggle));
        if (button.dataset.edit) show(entry);
        else {
            button.disabled = true;
            try {
                await api("admin/promotions/" + entry.id + "/activation", json("PATCH", { enabled: !entry.enabled }));
                await draw();
            } finally { button.disabled = false; }
        }
    });
    await draw();
}
