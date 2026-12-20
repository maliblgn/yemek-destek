// Renders <canvas data-chart='{"labels":[],"applications":[],"delivered":[],"capacity":[]}'> as a bar/line chart.
// Colours are read from the CSS tokens so the chart follows the light and dark themes.
(function () {
  "use strict";
  if (!window.Chart) return;

  var token = function (name) { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); };
  Chart.defaults.font.family = getComputedStyle(document.body).fontFamily;
  Chart.defaults.font.size = 12;
  var charts = [];

  function applyTheme(chart) {
    var text = token("--yd-chart-text");
    var datasets = chart.data.datasets;
    var capacity = token("--yd-chart-capacity");
    datasets[0].borderColor = datasets[0].backgroundColor = datasets[0].pointBackgroundColor = capacity;
    datasets[1].backgroundColor = datasets[1].hoverBackgroundColor = token("--yd-chart-applications");
    datasets[2].backgroundColor = datasets[2].hoverBackgroundColor = token("--yd-chart-delivered");
    chart.options.plugins.legend.labels.color = text;
    chart.options.scales.x.ticks.color = text;
    chart.options.scales.y.ticks.color = text;
    chart.options.scales.y.grid.color = token("--yd-chart-grid");
  }

  document.querySelectorAll("canvas[data-chart]").forEach(function (canvas) {
    var data;
    try { data = JSON.parse(canvas.getAttribute("data-chart")); } catch (e) { return; }

    var chart = new Chart(canvas, {
      data: {
        labels: data.labels,
        datasets: [
          { type: "line", label: "Kontenjan", data: data.capacity, borderDash: [5, 4], borderWidth: 2, pointRadius: 0, tension: 0.2, order: 0 },
          { type: "bar", label: "Başvuru", data: data.applications, borderRadius: 4, order: 2 },
          { type: "bar", label: "Teslim", data: data.delivered, borderRadius: 4, order: 1 }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: { mode: "index", intersect: false },
        plugins: { colors: { enabled: false }, legend: { position: "bottom", labels: { boxWidth: 12, usePointStyle: true } } },
        scales: {
          x: { grid: { display: false }, ticks: {} },
          y: { beginAtZero: true, ticks: { precision: 0 }, grid: {} }
        }
      }
    });
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) chart.options.animation = false;
    applyTheme(chart);
    chart.update("none");
    charts.push(chart);
  });

  new MutationObserver(function () {
    charts.forEach(function (chart) { applyTheme(chart); chart.update("none"); });
  }).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
})();
