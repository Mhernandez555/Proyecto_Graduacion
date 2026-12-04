const avisoEliminar = document.querySelector("[data-project-delete-notification]");

if (avisoEliminar) {
    const textoAviso = avisoEliminar.querySelector("[data-project-delete-message]");
    const confirmarEliminacion = avisoEliminar.querySelector("[data-project-delete-confirm]");
    const cancelarEliminacion = avisoEliminar.querySelector("[data-project-delete-cancel]");
    let formularioPendiente = null;

    function ocultarAviso() {
        avisoEliminar.hidden = true;
        confirmarEliminacion.hidden = true;
        cancelarEliminacion.hidden = true;
        formularioPendiente = null;
    }

    document.querySelectorAll("[data-confirm-project-delete]").forEach((formulario) => {
        formulario.addEventListener("submit", (evento) => {
            evento.preventDefault();
            formularioPendiente = formulario;
            textoAviso.textContent = "¿Desea eliminar este proyecto?";
            avisoEliminar.classList.remove("err");
            avisoEliminar.classList.add("delete-confirmation");
            avisoEliminar.setAttribute("role", "status");
            avisoEliminar.hidden = false;
            confirmarEliminacion.hidden = false;
            cancelarEliminacion.hidden = false;
            confirmarEliminacion.focus();
            avisoEliminar.scrollIntoView({ behavior: "smooth", block: "start" });
        });
    });

    document.querySelectorAll("[data-project-delete-blocked]").forEach((boton) => {
        boton.addEventListener("click", () => {
            ocultarAviso();
            textoAviso.textContent = boton.dataset.message;
            avisoEliminar.classList.remove("delete-confirmation");
            avisoEliminar.classList.add("err");
            avisoEliminar.setAttribute("role", "alert");
            avisoEliminar.hidden = false;
            avisoEliminar.focus();
            avisoEliminar.scrollIntoView({ behavior: "smooth", block: "start" });
        });
    });

    confirmarEliminacion.addEventListener("click", () => {
        if (formularioPendiente) {
            formularioPendiente.submit();
        }
    });

    cancelarEliminacion.addEventListener("click", () => {
        const botonOrigen = formularioPendiente && formularioPendiente.querySelector('button[type="submit"]');
        ocultarAviso();
        if (botonOrigen) {
            botonOrigen.focus();
        }
    });
}
