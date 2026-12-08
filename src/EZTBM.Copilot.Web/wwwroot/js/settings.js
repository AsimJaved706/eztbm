// Settings admin page (Settings/Usage plan section 3) -- password show/hide toggle only.
// Vanilla JS, same style as users-admin.js/login.js -- no framework.
(function () {
    var toggle = document.getElementById("apiKeyToggle");
    var input = document.getElementById("apiKeyInput");
    if (!toggle || !input) return;

    toggle.addEventListener("click", function () {
        var showing = input.type === "text";
        input.type = showing ? "password" : "text";
        toggle.textContent = showing ? "Show" : "Hide";
    });
})();
