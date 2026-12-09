(() => {
    "use strict";

    // Toggle password visibility
    document.querySelectorAll("[data-toggle-password]").forEach((button) => {
        button.addEventListener("click", () => {
            const targetId = button.getAttribute("data-toggle-password");
            const input = targetId ? document.getElementById(targetId) : null;
            if (!input) return;

            const isPassword = input.type === "password";
            input.type = isPassword ? "text" : "password";
            button.textContent = isPassword ? "Hide" : "Show";
        });
    });

    // Mobile sidebar menu
    const sidebar = document.getElementById("appSidebar");
    const openBtn = document.querySelector("[data-open-sidebar]");
    const closeBtn = document.querySelector("[data-close-sidebar]");

    if (sidebar && openBtn) {
        openBtn.addEventListener("click", () => sidebar.classList.add("is-open"));
    }
    if (sidebar && closeBtn) {
        closeBtn.addEventListener("click", () => sidebar.classList.remove("is-open"));
    }

    // Auto-submit forms when select inputs marked with data-auto-submit change
    document.querySelectorAll("[data-auto-submit]").forEach((el) => {
        el.addEventListener("change", () => {
            if (el.form) el.form.submit();
        });
    });
})();
