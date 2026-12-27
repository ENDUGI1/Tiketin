// Live updates over SignalR. Messages only say that something changed; the page then
// re-reads itself, so the server's access rules always apply.
//   data-live-region="name"  re-rendered in place when tickets or notifications change
//   data-watch-ticket="id"   shows #ticket-updated when that ticket changes
(function () {
  "use strict";

  if (!window.signalR) return;

  var regions = document.querySelectorAll("[data-live-region]");
  var watched = document.querySelector("[data-watch-ticket]");
  var ticketId = watched && watched.getAttribute("data-watch-ticket");
  var badge = document.getElementById("unread-badge");
  var toasts = document.getElementById("toasts");
  var timer = null;

  var connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/tickets")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000, 60000])
    .configureLogging(signalR.LogLevel.Error)
    .build();

  connection.on("queueChanged", scheduleRefresh);

  connection.on("ticketChanged", function (id) {
    scheduleRefresh();
    if (ticketId && id === ticketId) {
      document.getElementById("ticket-updated").hidden = false;
    }
  });

  connection.on("notificationAdded", function (message, url) {
    showToast(message, url);
    scheduleRefresh();
    refreshBadge();
  });

  connection.onreconnected(function () {
    // Anything may have changed while we were away.
    watch();
    scheduleRefresh();
    refreshBadge();
  });

  connection.start().then(watch).catch(function () { /* the page works without live updates */ });

  function watch() {
    if (ticketId) connection.invoke("WatchTicket", ticketId).catch(function () {});
  }

  // A burst of changes results in one refresh.
  function scheduleRefresh() {
    if (!regions.length) return;
    clearTimeout(timer);
    timer = setTimeout(refresh, 400);
  }

  function refresh() {
    fetch(window.location.href, { headers: { Accept: "text/html" }, credentials: "same-origin" })
      .then(function (res) {
        // A redirect means the session ended; leave the page as it is.
        return res.ok && !res.redirected ? res.text() : null;
      })
      .then(function (html) {
        if (!html) return;
        var next = new DOMParser().parseFromString(html, "text/html");
        regions.forEach(function (region) {
          var fresh = next.querySelector(
            '[data-live-region="' + region.getAttribute("data-live-region") + '"]');
          if (fresh) swap(region, fresh);
        });
        document.dispatchEvent(new CustomEvent("live:refreshed"));
      })
      .catch(function () { /* offline: the next change tries again */ });
  }

  function swap(region, fresh) {
    var known = {};
    region.querySelectorAll("[data-row]").forEach(function (row) {
      known[row.getAttribute("data-row")] = true;
    });
    region.replaceChildren.apply(region, Array.prototype.slice.call(fresh.childNodes));
    region.querySelectorAll("[data-row]").forEach(function (row) {
      if (!known[row.getAttribute("data-row")]) row.classList.add("row--new");
    });
  }

  function refreshBadge() {
    fetch("/api/v1/notifications/unread-count", { headers: { Accept: "application/json" } })
      .then(function (res) { return res.ok ? res.json() : null; })
      .then(function (body) {
        if (!body || !badge) return;
        badge.textContent = body.data.count > 99 ? "99+" : body.data.count;
        badge.hidden = body.data.count === 0;
      })
      .catch(function () {});
  }

  function showToast(message, url) {
    var toast = document.createElement("a");
    toast.className = "toast";
    toast.href = url;
    toast.textContent = message;
    toasts.appendChild(toast);
    setTimeout(function () { toast.remove(); }, 8000);
  }
})();
