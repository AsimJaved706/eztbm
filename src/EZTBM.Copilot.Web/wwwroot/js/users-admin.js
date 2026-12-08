// Users admin form (plan section 3) -- progressive disclosure: each scope checklist
// (Cost Centers / Services / Business Units) is only shown once the matching role checkbox is
// ticked. Vanilla JS, same style as login.js/chat.js -- no framework.
(function () {
    var roleToggles = document.querySelectorAll(".role-toggle");
    var scopeBoxes = document.querySelectorAll(".scope-checklist");

    function sync() {
        var checkedRoles = {};
        roleToggles.forEach(function (cb) {
            if (cb.checked) checkedRoles[cb.value] = true;
        });

        scopeBoxes.forEach(function (box) {
            var role = box.getAttribute("data-for-role");
            box.style.display = checkedRoles[role] ? "" : "none";
        });
    }

    roleToggles.forEach(function (cb) {
        cb.addEventListener("change", sync);
    });

    sync();
})();
