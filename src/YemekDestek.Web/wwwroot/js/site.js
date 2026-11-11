// All page behaviour lives here so the Content-Security-Policy can forbid inline scripts.
(function () {
  "use strict";

  // Show/hide password fields: <button data-toggle-password="#inputId">
  document.querySelectorAll("[data-toggle-password]").forEach(function (btn) {
    btn.addEventListener("click", function () {
      var input = document.querySelector(btn.getAttribute("data-toggle-password"));
      if (!input) return;
      var show = input.type === "password";
      input.type = show ? "text" : "password";
      btn.setAttribute("aria-pressed", String(show));
      btn.setAttribute("aria-label", show ? "Şifreyi gizle" : "Şifreyi göster");
      var icon = btn.querySelector("i");
      if (icon) icon.className = show ? "bi bi-eye-slash-fill" : "bi bi-eye-fill";
    });
  });

  // Mobile sidebar
  var toggle = document.querySelector("[data-sidebar-toggle]");
  var sidebar = document.querySelector(".yd-sidebar");
  if (toggle && sidebar) {
    toggle.addEventListener("click", function () {
      var open = sidebar.classList.toggle("open");
      toggle.setAttribute("aria-expanded", String(open));
    });
  }

  // Confirmation for destructive forms: <form data-confirm="...">
  document.querySelectorAll("form[data-confirm]").forEach(function (form) {
    form.addEventListener("submit", function (e) {
      if (!window.confirm(form.getAttribute("data-confirm"))) e.preventDefault();
    });
  });

  // Prevent double submits on slow connections.
  document.querySelectorAll("form").forEach(function (form) {
    form.addEventListener("submit", function (e) {
      if (e.defaultPrevented) return;
      if (window.jQuery && jQuery(form).data("validator") && !jQuery(form).valid()) return;
      form.querySelectorAll("button[type=submit]").forEach(function (b) {
        if (b.hasAttribute("data-no-lock")) return;
        setTimeout(function () { b.disabled = true; }, 0);
      });
    });
  });

  // Phone input: keep digits only, at most 10 (5XXXXXXXXX)
  document.querySelectorAll("input[data-phone]").forEach(function (input) {
    input.addEventListener("input", function () {
      var digits = input.value.replace(/\D/g, "");
      if (digits.startsWith("90") && digits.length > 10) digits = digits.slice(2);
      if (digits.startsWith("0")) digits = digits.slice(1);
      input.value = digits.slice(0, 10);
    });
  });

  // Live queue position: <div data-queue-url="..."> with [data-queue-position], [data-queue-total], [data-queue-bar]
  var queue = document.querySelector("[data-queue-url]");
  if (queue) {
    var refresh = function () {
      fetch(queue.getAttribute("data-queue-url"), { headers: { "Accept": "application/json" }, credentials: "same-origin" })
        .then(function (r) { return r.ok ? r.json() : null; })
        .then(function (data) {
          if (!data) return;
          if (data.reload) { window.location.reload(); return; }
          var pos = queue.querySelector("[data-queue-position]");
          var total = queue.querySelector("[data-queue-total]");
          var bar = queue.querySelector("[data-queue-bar]");
          var state = queue.querySelector("[data-queue-state]");
          if (pos) pos.textContent = data.position;
          if (total) total.textContent = data.total;
          if (bar) bar.style.width = Math.min(100, Math.round(data.capacity / Math.max(data.position, 1) * 100)) + "%";
          if (state) {
            state.textContent = data.withinCapacity ? "Şu an kontenjan içindesiniz" : "Şu an kontenjan dışındasınız";
            state.className = "yd-pill " + (data.withinCapacity ? "badge-soft-green" : "badge-soft-yellow");
          }
        })
        .catch(function () { /* network blips are expected on mobile; next tick retries */ });
    };
    setInterval(refresh, 20000);
  }

  // Auto-submit selects: <select data-autosubmit>
  document.querySelectorAll("select[data-autosubmit]").forEach(function (s) {
    s.addEventListener("change", function () { s.form && s.form.submit(); });
  });

  // Print button
  document.querySelectorAll("[data-print]").forEach(function (b) {
    b.addEventListener("click", function () { window.print(); });
  });
})();
