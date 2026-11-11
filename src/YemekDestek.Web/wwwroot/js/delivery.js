// Camera QR scanning on the staff delivery screen. Submits the decoded payload to the same lookup the code form uses.
(function () {
  "use strict";
  var start = document.getElementById("scanStart");
  var stop = document.getElementById("scanStop");
  var reader = document.getElementById("reader");
  var status = document.getElementById("scanStatus");
  var form = document.getElementById("qrForm");
  var value = document.getElementById("qrValue");
  if (!start || !reader || !form) return;

  if (!window.Html5Qrcode || !window.isSecureContext) {
    start.disabled = true;
    status.textContent = window.isSecureContext
      ? "Kamera okuyucu yüklenemedi. Teslim kodunu elle girin."
      : "Kamera yalnızca güvenli (https) bağlantıda çalışır. Teslim kodunu elle girin.";
    return;
  }

  var scanner = null;
  var busy = false;

  function setRunning(running) {
    reader.hidden = !running;
    start.hidden = running;
    stop.hidden = !running;
  }

  function halt() {
    if (!scanner) return Promise.resolve();
    var s = scanner;
    scanner = null;
    return s.stop().catch(function () { }).then(function () { setRunning(false); });
  }

  start.addEventListener("click", function () {
    scanner = new Html5Qrcode("reader");
    setRunning(true);
    status.textContent = "QR kodu çerçeveye getirin…";
    scanner.start(
      { facingMode: "environment" },
      { fps: 10, qrbox: { width: 240, height: 240 } },
      function (text) {
        if (busy) return;
        busy = true;
        status.textContent = "Kod okundu, sorgulanıyor…";
        if (navigator.vibrate) navigator.vibrate(80);
        halt().then(function () {
          value.value = text;
          form.submit();
        });
      },
      function () { /* frames without a code are normal */ }
    ).catch(function () {
      setRunning(false);
      scanner = null;
      status.textContent = "Kameraya erişilemedi. Tarayıcı iznini kontrol edin veya teslim kodunu elle girin.";
    });
  });

  stop.addEventListener("click", function () {
    halt();
    status.textContent = "Kamera kapatıldı.";
  });

  window.addEventListener("pagehide", halt);

  // Keep the manual code field digits-only.
  var code = document.getElementById("code");
  if (code) code.addEventListener("input", function () { code.value = code.value.replace(/\D/g, "").slice(0, 6); });
})();
