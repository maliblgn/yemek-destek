// Renders <canvas data-chart='{"labels":[],"applications":[],"delivered":[],"capacity":[]}'> as a bar/line chart.
(function () {
  "use strict";
  if (!window.Chart) return;

  Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
  Chart.defaults.font.size = 12;
  Chart.defaults.color = "#6b7280";
  var charts = [];
  function updateTheme() {
    var dark = document.documentElement.dataset.theme === "dark";
    var text = dark ? "#adb9ac" : "#6b7280";
    charts.forEach(function (chart) {
      chart.options.plugins.legend.labels.color = text;
      chart.options.scales.x.ticks.color = text;
      chart.options.scales.y.ticks.color = text;
      chart.options.scales.y.grid.color = dark ? "#354139" : "#eef0f4";
      chart.update("none");
    });
  }

  document.querySelectorAll("canvas[data-chart]").forEach(function (canvas) {
    var data;
    try { data = JSON.parse(canvas.getAttribute("data-chart")); } catch (e) { return; }

    charts.push(new Chart(canvas, {
      data: {
        labels: data.labels,
        datasets: [
          { type: "line", label: "Kontenjan", data: data.capacity, borderColor: "#7c5cd6", backgroundColor: "#7c5cd6", borderDash: [5, 4], pointRadius: 0, tension: 0.2, order: 0 },
          { type: "bar", label: "Başvuru", data: data.applications, backgroundColor: "#bfe2f9", borderRadius: 4, order: 2 },
          { type: "bar", label: "Teslim", data: data.delivered, backgroundColor: "#ffc107", borderRadius: 4, order: 1 }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: { mode: "index", intersect: false },
        plugins: { legend: { position: "bottom", labels: { boxWidth: 12, usePointStyle: true } } },
        scales: {
          x: { grid: { display: false } },
          y: { beginAtZero: true, ticks: { precision: 0 }, grid: { color: "#eef0f4" } }
        }
      }
    }));
  });
  updateTheme();
  new MutationObserver(updateTheme).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
})();
