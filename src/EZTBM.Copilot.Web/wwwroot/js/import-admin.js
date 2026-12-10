// Import Data admin form -- turns the bare <input type="file"> into a drag-and-drop zone with a
// filename chip, and disables the submit button with a busy label while the upload (parse +
// validate + write) is in flight server-side. Vanilla JS, same style as users-admin.js.
(function () {
    var form = document.getElementById("importForm");
    var dropzone = document.getElementById("importDropzone");
    var input = document.getElementById("fileInput");
    var filenameBox = document.getElementById("importFilename");
    var filenameText = document.getElementById("importFilenameText");
    var removeBtn = document.getElementById("importRemoveFile");
    var submit = document.getElementById("importSubmit");
    if (!form || !dropzone || !input) return;

    function showFile(file) {
        if (!file) {
            filenameBox.classList.add("d-none");
            return;
        }
        filenameText.textContent = file.name;
        filenameBox.classList.remove("d-none");
    }

    input.addEventListener("change", function () {
        showFile(input.files && input.files[0]);
    });

    ["dragenter", "dragover"].forEach(function (evt) {
        dropzone.addEventListener(evt, function (e) {
            e.preventDefault();
            dropzone.classList.add("import-dropzone--active");
        });
    });

    ["dragleave", "drop"].forEach(function (evt) {
        dropzone.addEventListener(evt, function (e) {
            e.preventDefault();
            dropzone.classList.remove("import-dropzone--active");
        });
    });

    dropzone.addEventListener("drop", function (e) {
        var files = e.dataTransfer && e.dataTransfer.files;
        if (files && files.length > 0) {
            input.files = files;
            showFile(files[0]);
        }
    });

    if (removeBtn) {
        removeBtn.addEventListener("click", function (e) {
            e.preventDefault();
            e.stopPropagation();
            input.value = "";
            showFile(null);
        });
    }

    form.addEventListener("submit", function () {
        submit.disabled = true;
        submit.textContent = "Uploading...";
    });
})();
