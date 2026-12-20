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

  // Mobile menus (public dropdown and panel sidebar) share one behaviour:
  // backdrop, Escape and outside click close it, focus moves in on open and back to the toggle on close.
  var backdrop = document.querySelector("[data-menu-backdrop]");
  var setupMenu = function (toggle, panel, options) {
    if (!toggle || !panel) return;
    var isOpen = function () { return toggle.getAttribute("aria-expanded") === "true"; };
    var setOpen = function (open, restoreFocus) {
      if (open === isOpen()) return;
      options.apply(open);
      toggle.setAttribute("aria-expanded", String(open));
      toggle.setAttribute("aria-label", open ? "Menüyü kapat" : "Menüyü aç");
      var icon = toggle.querySelector("i");
      if (icon) icon.className = open ? "bi bi-x-lg" : "bi bi-list";
      if (backdrop) backdrop.hidden = !open;
      if (open) {
        var first = panel.querySelector("a, button");
        if (first) first.focus();
      } else if (restoreFocus) {
        toggle.focus();
      }
    };
    toggle.addEventListener("click", function () { setOpen(!isOpen(), true); });
    document.addEventListener("keydown", function (event) {
      if (event.key === "Escape" && isOpen()) setOpen(false, true);
    });
    document.addEventListener("click", function (event) {
      if (isOpen() && !panel.contains(event.target) && !toggle.contains(event.target)) setOpen(false, false);
    });
    panel.addEventListener("focusout", function (event) {
      if (isOpen() && event.relatedTarget && !panel.contains(event.relatedTarget) && !toggle.contains(event.relatedTarget)) setOpen(false, false);
    });
    panel.addEventListener("click", function (event) { if (event.target.closest("a")) setOpen(false, false); });
    window.matchMedia(options.query).addEventListener("change", function () { setOpen(false, false); });
  };

  var publicToggle = document.querySelector("[data-public-menu-toggle]");
  if (publicToggle) {
    var publicHeader = publicToggle.closest(".yd-topbar");
    setupMenu(publicToggle, document.getElementById(publicToggle.getAttribute("aria-controls")), {
      query: "(max-width: 1199.98px)",
      apply: function (open) { publicHeader.classList.toggle("is-nav-open", open); }
    });
  }

  var sidebarToggle = document.querySelector("[data-sidebar-toggle]");
  var sidebar = document.querySelector(".yd-sidebar");
  if (sidebarToggle && sidebar) {
    setupMenu(sidebarToggle, sidebar, {
      query: "(max-width: 991.98px)",
      apply: function (open) { sidebar.classList.toggle("open", open); }
    });
  }

  // Stacked tables: on narrow screens each cell shows its column name, taken from the header.
  document.querySelectorAll("table.yd-table-stack").forEach(function (table) {
    var labels = Array.from(table.querySelectorAll("thead th")).map(function (th) {
      if (th.hasAttribute("data-label")) return th.getAttribute("data-label");
      var hidden = th.querySelector(".visually-hidden");
      return hidden && hidden.textContent.trim() === th.textContent.trim() ? "" : th.textContent.trim();
    });
    table.querySelectorAll("tbody tr").forEach(function (row) {
      var column = 0;
      Array.from(row.cells).forEach(function (cell) {
        if (!cell.hasAttribute("data-label") && labels[column]) cell.setAttribute("data-label", labels[column]);
        column += cell.colSpan || 1;
      });
    });
  });

  // Tie server-side and unobtrusive validation messages to their fields for screen readers.
  document.querySelectorAll("[data-valmsg-for]").forEach(function (message, index) {
    var field = document.getElementsByName(message.getAttribute("data-valmsg-for"))[0];
    if (!field) return;
    if (!message.id) message.id = "val-" + index + "-" + field.name.replace(/\W/g, "");
    var described = (field.getAttribute("aria-describedby") || "").split(" ").filter(Boolean);
    if (described.indexOf(message.id) < 0) described.push(message.id);
    field.setAttribute("aria-describedby", described.join(" "));
    message.setAttribute("aria-live", "polite");
    if (message.classList.contains("field-validation-error")) field.setAttribute("aria-invalid", "true");
  });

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
            state.textContent = data.withinCapacity == null ? "Ön başvuru alındı; porsiyon sayısı bekleniyor" : data.withinCapacity ? "Şu an kontenjan içindesiniz" : "Şu an kontenjan dışındasınız";
            state.className = "yd-pill " + (data.withinCapacity ? "badge-soft-green" : "badge-soft-yellow");
          }
          var capacityLabel = queue.querySelector("[data-queue-capacity]");
          if (capacityLabel) capacityLabel.textContent = data.capacity > 0 ? data.capacity : "Belirleniyor";
        })
        .catch(function () { /* network blips are expected on mobile; next tick retries */ });
    };
    setInterval(refresh, 20000);
  }

  // Auto-submit selects: <select data-autosubmit>
  document.querySelectorAll("select[data-autosubmit]").forEach(function (s) {
    s.addEventListener("change", function () { s.form && s.form.submit(); });
  });

  // Public distribution cards: local countdown, aggregate counts refreshed from the server.
  var distributions = document.querySelector("[data-distributions-url]");
  if (distributions) {
    var serverTime = Date.parse(distributions.dataset.serverTime);
    var clockOffset = Number.isFinite(serverTime) ? serverTime - Date.now() : 0;
    var cards = Array.from(distributions.querySelectorAll("[data-day-id]"));
    var formatRemaining = function (milliseconds) {
      var seconds = Math.max(0, Math.ceil(milliseconds / 1000));
      var hours = Math.floor(seconds / 3600);
      var minutes = Math.floor(seconds % 3600 / 60);
      var rest = seconds % 60;
      return (hours ? String(hours).padStart(2, "0") + ":" : "") + String(minutes).padStart(2, "0") + ":" + String(rest).padStart(2, "0");
    };
    var tick = function () {
      var now = Date.now() + clockOffset;
      cards.forEach(function (card) {
        var label = card.querySelector("[data-countdown-label]");
        var value = card.querySelector("[data-countdown-value]");
        if (!label || !value) return;
        var phase = card.dataset.phase;
        var opens = Date.parse(card.dataset.opensAt);
        var closes = Date.parse(card.dataset.closesAt);
        var starts = Date.parse(card.dataset.pickupStartsAt);
        var ends = Date.parse(card.dataset.pickupEndsAt);
        var target = null;
        if (phase === "Cancelled") { label.textContent = "Dağıtım"; value.textContent = "İptal edildi"; }
        else if (phase === "Completed" || now >= ends) { label.textContent = "Teslim süresi"; value.textContent = "Sona erdi"; }
        else if (now < opens) { label.textContent = "Başvuru açılmasına"; target = opens; }
        else if (now < closes && (phase === "Accepting" || phase === "Upcoming")) { label.textContent = "Başvuru bitimine"; target = closes; }
        else if (phase === "AwaitingCapacity") { label.textContent = "Başvurular kapandı"; value.textContent = "Porsiyon bekleniyor"; }
        else if (phase === "Accepting" || phase === "AwaitingAllocation" || phase === "Upcoming") { label.textContent = "Başvurular kapandı"; value.textContent = "Sonuç bekleniyor"; }
        else if (now < starts) { label.textContent = "Teslim başlamasına"; target = starts; }
        else { label.textContent = "Teslim bitimine"; target = ends; }
        if (target !== null && Number.isFinite(target)) value.textContent = formatRemaining(target - now);
        var action = card.querySelector("[data-day-action]");
        if (action) action.hidden = !(now >= opens && now < closes && (phase === "Accepting" || phase === "Upcoming"));
      });
    };
    var refreshing = false;
    var refreshDistributions = function () {
      if (document.hidden || refreshing) return;
      refreshing = true;
      fetch(distributions.dataset.distributionsUrl, { headers: { "Accept": "application/json" }, cache: "no-store", credentials: "same-origin" })
        .then(function (response) { if (!response.ok) throw new Error("Status unavailable"); return response.json(); })
        .then(function (data) {
          var current = Date.parse(data.serverTime);
          if (Number.isFinite(current)) clockOffset = current - Date.now();
          var byId = new Map(data.distributions.map(function (item) { return [String(item.id), item]; }));
          cards.forEach(function (card) {
            var item = byId.get(card.dataset.dayId);
            if (!item) return;
            card.dataset.phase = item.phase;
            card.dataset.opensAt = item.opensAt; card.dataset.closesAt = item.closesAt;
            card.dataset.pickupStartsAt = item.pickupStartsAt; card.dataset.pickupEndsAt = item.pickupEndsAt;
            card.querySelector("[data-day-capacity]").textContent = item.capacity > 0 ? item.capacity : "Belirleniyor";
            card.querySelector("[data-day-applications]").textContent = item.applications;
            var badge = card.querySelector("[data-day-phase]");
            if (badge) { badge.textContent = item.phaseLabel; badge.className = "yd-pill " + item.badge; }
            var percentage = item.capacity > 0 ? Math.min(100, Math.floor(item.applications * 100 / item.capacity)) : 0;
            card.querySelector("[data-demand-ratio]").textContent = item.capacity > 0 ? item.applications + " / " + item.capacity : "Henüz belli değil";
            var track = card.querySelector("[data-demand-track]");
            track.hidden = item.capacity <= 0;
            card.querySelector("[data-demand-label]").hidden = item.capacity <= 0;
            card.querySelector("[data-demand-unknown]").hidden = item.capacity > 0;
            track.setAttribute("aria-valuenow", String(percentage));
            track.setAttribute("aria-valuetext", item.capacity > 0 ? item.applications + " başvuru, " + item.capacity + " porsiyon" : "Porsiyon sayısı henüz belli değil");
            card.querySelector("[data-demand-fill]").style.width = percentage + "%";
            card.querySelector("[data-demand-note]").textContent = item.capacity <= 0
              ? "Ön başvuru alınıyor. Porsiyon sayısı açıklanınca sonuçlar kesinleşir."
              : item.applications > item.capacity ? "Porsiyonu aşan başvurular sıralama sonunda bekleme listesine alınır."
              : "Bu oran başvuru yoğunluğunu gösterir; yemek garantisi değildir.";
          });
          tick();
        })
        .catch(function () { /* Keep the last known values during a temporary outage. */ })
        .finally(function () { refreshing = false; });
    };
    tick();
    setInterval(tick, 1000);
    setInterval(refreshDistributions, 20000);
    document.addEventListener("visibilitychange", function () { if (!document.hidden) { tick(); refreshDistributions(); } });
  }

  // Print button
  document.querySelectorAll("[data-print]").forEach(function (b) {
    b.addEventListener("click", function () { window.print(); });
  });
})();

