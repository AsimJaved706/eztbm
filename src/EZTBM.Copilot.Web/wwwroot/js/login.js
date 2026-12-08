// Login page cascading dropdown (brief 4.1). Calls LoginController.GetUsers on the Web app
// itself -- the browser never talks to AiService directly.
(function () {
    var companySelect = document.getElementById("companySelect");
    var userSelect = document.getElementById("userSelect");

    companySelect.addEventListener("change", function () {
        var companyId = companySelect.value;
        userSelect.innerHTML = "";
        userSelect.disabled = true;

        if (!companyId) {
            var placeholder = document.createElement("option");
            placeholder.value = "";
            placeholder.textContent = "-- Select a company first --";
            userSelect.appendChild(placeholder);
            return;
        }

        fetch("/Login/GetUsers?companyId=" + encodeURIComponent(companyId))
            .then(function (response) { return response.json(); })
            .then(function (users) {
                userSelect.innerHTML = "";
                if (users.length === 0) {
                    var none = document.createElement("option");
                    none.value = "";
                    none.textContent = "-- No users for this company --";
                    userSelect.appendChild(none);
                    return;
                }
                users.forEach(function (u) {
                    var option = document.createElement("option");
                    option.value = u.userId;
                    option.textContent = u.name + " (" + u.roleLabel + ")";
                    userSelect.appendChild(option);
                });
                userSelect.disabled = false;
            });
    });
})();
