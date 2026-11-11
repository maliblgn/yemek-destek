// Renders <canvas data-chart='{"labels":[],"applications":[],"delivered":[],"capacity":[]}'> as a bar/line chart.
(function () {
  "use strict";
  if (!window.Chart) return;

  Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
  Chart.defaults.font.size = 12;
  Chart.defaults.color = "#6b7280";

  document.querySelectorAll("canvas[data-chart]").forEach(function (canvas) {
    var data;
    try { data = JSON.parse(canvas.getAttribute("data-chart")); } catch (e) { return; }

    new Chart(canvas, {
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
    });
  });
})();
