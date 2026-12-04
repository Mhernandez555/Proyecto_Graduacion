document.querySelectorAll("[data-password-toggle]").forEach((toggle) => {
    const input = toggle.parentElement.querySelector("input");
    if (!input) {
        return;
    }

    toggle.addEventListener("click", () => {
        const mostrar = input.type === "password";
        input.type = mostrar ? "text" : "password";
        toggle.setAttribute("aria-label", mostrar ? "Ocultar contraseña" : "Mostrar contraseña");
        toggle.setAttribute("title", mostrar ? "Ocultar contraseña" : "Mostrar contraseña");
    });
});
