(function () {
    "use strict";
    var root = document.documentElement;
    var theme = "light";
    var fixed = root.getAttribute("data-theme-fixed");
    try { if (localStorage.getItem("yd.theme") === "dark") theme = "dark"; } catch (_) { }
    if (fixed) theme = fixed;
    function apply(value) {
        if (fixed) value = fixed;
        theme = value;
        root.dataset.theme = value;
        root.dataset.bsTheme = value;
        var meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.content = value === "dark" ? "#171e1b" : "#fffefa";
        document.querySelectorAll("[data-theme-toggle]").forEach(function (button) {
            var dark = value === "dark";
            var label = dark ? "Açık temaya geç" : "Koyu temaya geç";
            button.setAttribute("aria-label", label);
            button.setAttribute("title", label);
            button.setAttribute("aria-pressed", String(dark));
            button.querySelector("i").className = dark ? "bi bi-sun" : "bi bi-moon";
        });
    }
    apply(theme);
    document.addEventListener("DOMContentLoaded", function () {
        apply(theme);
        document.querySelectorAll("[data-theme-toggle]").forEach(function (button) {
            button.addEventListener("click", function () {
                apply(theme === "dark" ? "light" : "dark");
                try { localStorage.setItem("yd.theme", theme); } catch (_) { }
            });
        });
    });
    window.addEventListener("storage", function (event) {
        if (event.key === "yd.theme") apply(event.newValue === "dark" ? "dark" : "light");
    });
}());
