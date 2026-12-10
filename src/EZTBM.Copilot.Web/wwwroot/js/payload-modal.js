// Log/API Log "view payload" buttons -- opens the full text in a shared modal instead of
// expanding inline (a native <details> block holding a multi-KB JSON payload inline in a dense
// table row used to blow the row height out to hundreds of pixels and wreck the table's flow).
(function () {
    var modalEl = document.getElementById("payloadModal");
    if (!modalEl) return;

    var modal = new bootstrap.Modal(modalEl);
    var titleEl = document.getElementById("payloadModalLabel");
    var bodyEl = document.getElementById("payloadModalBody");

    document.addEventListener("click", function (e) {
        var btn = e.target.closest(".payload-view-btn");
        if (!btn) return;

        titleEl.textContent = btn.getAttribute("data-title") || "Details";
        bodyEl.textContent = btn.getAttribute("data-payload") || "";
        modal.show();
    });
})();
