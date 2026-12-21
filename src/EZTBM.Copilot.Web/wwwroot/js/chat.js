// Chat page (brief 4.2). Vanilla JS, fetch-based. No SPA framework, no markdown library --
// simple markdown tables are converted to HTML tables with a small regex-based parser.
(function () {
    var messagesEl = document.getElementById("messages");
    var emptyStateEl = document.getElementById("chatEmptyState");
    var input = document.getElementById("messageInput");
    var sendButton = document.getElementById("sendButton");
    var conversationIdField = document.getElementById("conversationId");
    var newConversationLink = document.getElementById("newConversationLink");
    var tableExportCounter = 0;

    function escapeHtml(text) {
        var div = document.createElement("div");
        div.textContent = text;
        return div.innerHTML;
    }

    function hideEmptyState() {
        if (emptyStateEl) emptyStateEl.style.display = "none";
    }

    // Inline formatting within a single line, applied AFTER escaping (escapeHtml already ran,
    // so this is just text-level regex -- ** and ` aren't HTML-significant characters, so this
    // is safe to run on already-escaped text).
    function inlineFormat(escapedText) {
        return escapedText
            .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
            .replace(/`([^`]+)`/g, "<code>$1</code>");
    }

    function isBulletLine(line) {
        return /^\s*[-*]\s+/.test(line);
    }

    function bulletText(line) {
        return line.replace(/^\s*[-*]\s+/, "");
    }

    // Detects a markdown table (header row + |---|---| separator row) and bullet lists ("- " /
    // "* " lines) -- the two shapes the model's answers actually use beyond plain prose. Still no
    // markdown library, no fancy UI -- just enough hand-rolled parsing to stop literal "-" and
    // "**" characters from leaking into the chat bubble instead of rendering.
    function markdownToHtml(text) {
        var lines = text.split("\n");
        var html = "";
        var i = 0;
        var separatorPattern = /^\s*\|?\s*:?-{3,}:?\s*(\|\s*:?-{3,}:?\s*)+\|?\s*$/;

        while (i < lines.length) {
            var line = lines[i];
            var isHeaderRow = line.indexOf("|") !== -1;
            var nextLine = lines[i + 1] || "";

            if (isHeaderRow && separatorPattern.test(nextLine)) {
                var tableId = "chat-table-" + (++tableExportCounter);
                var headerCells = splitRow(line);
                var tableHtml = "<div class=\"chat-table-wrap\"><table class=\"chat-table\" id=\"" + tableId + "\"><thead><tr>";
                headerCells.forEach(function (cell) {
                    tableHtml += "<th>" + inlineFormat(escapeHtml(cell)) + "</th>";
                });
                tableHtml += "</tr></thead><tbody>";

                var j = i + 2;
                var dataRowCount = 0;
                while (j < lines.length && lines[j].indexOf("|") !== -1 && lines[j].trim() !== "") {
                    var rowCells = splitRow(lines[j]);
                    tableHtml += "<tr>";
                    rowCells.forEach(function (cell) {
                        tableHtml += "<td>" + inlineFormat(escapeHtml(cell)) + "</td>";
                    });
                    tableHtml += "</tr>";
                    j++;
                    dataRowCount++;
                }
                tableHtml += "</tbody></table>";
                tableHtml += "<button type=\"button\" class=\"chat-table-export\" data-table-id=\"" + tableId + "\">Export to Excel</button>";
                // This table is just the chat's top-N summary (every tool caps its own result) --
                // once there's more than a handful of rows, make it obvious there may be more
                // underlying data than what's shown, and point at the real bulk-export page for it.
                if (dataRowCount > 4) {
                    tableHtml += "<a href=\"/ActualsExport\" class=\"chat-table-export\" style=\"text-decoration:none;\">Need the full data? Export here &rarr;</a>";
                }
                tableHtml += "</div>";
                html += tableHtml;
                i = j;
            } else if (isBulletLine(line)) {
                // A blank line between bullet items is a common model-output habit (a "loose"
                // list) -- still one list, not one single-item list per item with gaps between.
                // Only a non-blank, non-bullet line actually ends the list.
                var listHtml = "<ul>";
                while (i < lines.length && (isBulletLine(lines[i]) || lines[i].trim() === "")) {
                    if (isBulletLine(lines[i])) {
                        listHtml += "<li>" + inlineFormat(escapeHtml(bulletText(lines[i]))) + "</li>";
                        i++;
                    } else {
                        var peekIndex = i + 1;
                        if (peekIndex < lines.length && isBulletLine(lines[peekIndex])) {
                            i++; // blank line sits between two bullets -- skip it, stay in the list
                        } else {
                            break; // blank line followed by non-bullet (or end of text) -- list is done
                        }
                    }
                }
                listHtml += "</ul>";
                html += listHtml;
            } else if (line.trim() === "") {
                html += "<br>";
                i++;
            } else {
                html += "<p>" + inlineFormat(escapeHtml(line)) + "</p>";
                i++;
            }
        }
        return html;
    }

    function splitRow(line) {
        var trimmed = line.trim();
        if (trimmed.charAt(0) === "|") trimmed = trimmed.substring(1);
        if (trimmed.charAt(trimmed.length - 1) === "|") trimmed = trimmed.substring(0, trimmed.length - 1);
        return trimmed.split("|").map(function (c) { return c.trim(); });
    }

    function appendBubble(role, html, extraClass) {
        hideEmptyState();
        var row = document.createElement("div");
        row.className = "chat-row " + (role === "user" ? "chat-row--user" : "chat-row--assistant");
        var bubble = document.createElement("div");
        bubble.className = "chat-bubble " + (role === "user" ? "chat-bubble--user" : "chat-bubble--assistant") + (extraClass ? " " + extraClass : "");
        bubble.innerHTML = html;
        row.appendChild(bubble);
        messagesEl.appendChild(row);
        messagesEl.scrollTop = messagesEl.scrollHeight;
        return bubble;
    }

    function appendTypingIndicator() {
        return appendBubble("assistant", "<span class=\"chat-typing\"><span></span><span></span><span></span></span>");
    }

    function appendUserMessage(text) {
        appendBubble("user", "<p>" + escapeHtml(text) + "</p>");
    }

    // Shared by a message just sent (full ChatResponse) and a message reloaded from history
    // (MessageDto, enriched server-side with the same aiCalls/tokens/cost/duration stats
    // rebuilt from AiRequestLog by RequestId) -- same meta line either way, built from
    // whichever of the two shapes actually has a requestId + aiCalls on it.
    function buildMetaHtml(stats) {
        if (!stats || !stats.requestId || stats.aiCalls === null || stats.aiCalls === undefined) return "";
        var totalTokens = (stats.inputTokens || 0) + (stats.cachedTokens || 0) + (stats.outputTokens || 0);
        return "<div class=\"chat-meta\">"
            + "<span>Request " + String(stats.requestId).substring(0, 8) + "&hellip;</span>"
            + "<span>&middot;</span><span>" + stats.aiCalls + " AI call" + (stats.aiCalls === 1 ? "" : "s") + "</span>"
            + "<span>&middot;</span><span>" + totalTokens + " tokens</span>"
            + "<span>&middot;</span><span>$" + Number(stats.costUsd || 0).toFixed(4) + "</span>"
            + "<span>&middot;</span><span>" + (stats.durationMs || 0) + " ms</span>"
            + "<span>&middot;</span><a href=\"/Log?requestId=" + stats.requestId + "\">View log &rarr;</a>"
            + "</div>";
    }

    function appendAssistantAnswer(response) {
        var answerHtml = markdownToHtml(response.answer);
        appendBubble("assistant", answerHtml + buildMetaHtml(response));
    }

    // Client-side only -- the table is already correctly scoped/authorized data rendered for
    // this logged-in user, so exporting it is just re-serializing what's already on screen, not
    // a new server round-trip or a new authorization surface. Every table a chat answer can show
    // is small (the tools themselves cap at top-5/top-10 rows), so this is sufficient for
    // everything the chat actually displays -- a dedicated bulk/row-level export (thousands of
    // rows, bypassing the LLM entirely) is a separate, not-yet-built feature, not this one.
    function csvEscapeCell(text) {
        if (/[",\n]/.test(text)) {
            return "\"" + text.replace(/"/g, "\"\"") + "\"";
        }
        return text;
    }

    function tableToCsv(table) {
        var rows = [];
        table.querySelectorAll("tr").forEach(function (tr) {
            var cells = [];
            tr.querySelectorAll("th,td").forEach(function (cell) {
                cells.push(csvEscapeCell(cell.textContent.trim()));
            });
            rows.push(cells.join(","));
        });
        return rows.join("\r\n");
    }

    function downloadCsv(csvText, filename) {
        var blob = new Blob(["\uFEFF" + csvText], { type: "text/csv;charset=utf-8;" }); // BOM so Excel detects UTF-8
        var url = URL.createObjectURL(blob);
        var link = document.createElement("a");
        link.href = url;
        link.download = filename;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        URL.revokeObjectURL(url);
    }

    messagesEl.addEventListener("click", function (e) {
        var button = e.target.closest(".chat-table-export");
        if (!button) return;
        var table = document.getElementById(button.getAttribute("data-table-id"));
        if (!table) return;
        downloadCsv(tableToCsv(table), "eztbm-export-" + Date.now() + ".csv");
    });

    function clearMessages() {
        messagesEl.innerHTML = "";
        if (emptyStateEl) {
            emptyStateEl.style.display = "";
            messagesEl.appendChild(emptyStateEl);
        }
    }

    function setActiveConversation(id) {
        document.querySelectorAll(".conversation-link").forEach(function (link) {
            link.classList.toggle("is-active", link.getAttribute("data-id") === id);
        });
    }

    // Keeps the open conversation in the URL (like chatgpt.com/c/<id>) so a browser refresh
    // reopens the same conversation instead of landing back on the blank "new chat" state --
    // pushState only, never a navigation, so this never interrupts an in-flight send().
    function setUrlConversationId(conversationId) {
        var url = conversationId ? "/Chat?conversationId=" + encodeURIComponent(conversationId) : "/Chat";
        if (window.location.pathname + window.location.search !== url)
            window.history.pushState({ conversationId: conversationId || null }, "", url);
    }

    function loadConversation(conversationId) {
        clearMessages();
        conversationIdField.value = conversationId;
        setActiveConversation(conversationId);
        fetch("/Chat/GetMessages?conversationId=" + encodeURIComponent(conversationId))
            .then(function (r) { return r.json(); })
            .then(function (messages) {
                messages.forEach(function (m) {
                    if (m.role === "user") {
                        appendUserMessage(m.content);
                    } else {
                        appendBubble("assistant", markdownToHtml(m.content) + buildMetaHtml(m));
                    }
                });
            });
    }

    document.querySelectorAll(".conversation-link").forEach(function (link) {
        link.addEventListener("click", function (e) {
            e.preventDefault();
            var id = link.getAttribute("data-id");
            setUrlConversationId(id);
            loadConversation(id);
        });
    });

    newConversationLink.addEventListener("click", function (e) {
        e.preventDefault();
        conversationIdField.value = "";
        setActiveConversation(null);
        setUrlConversationId(null);
        clearMessages();
        input.focus();
    });

    // Back/forward navigation between conversations without a full page reload.
    window.addEventListener("popstate", function (e) {
        var id = e.state && e.state.conversationId;
        if (id) {
            loadConversation(id);
        } else {
            conversationIdField.value = "";
            setActiveConversation(null);
            clearMessages();
        }
    });

    // Page just loaded (fresh visit or a refresh) with a conversation already open server-side
    // (rendered into the hidden input from the "?conversationId=" query string) -- reload its
    // messages instead of showing the empty "new chat" state.
    if (conversationIdField.value) {
        loadConversation(conversationIdField.value);
    }

    function send() {
        var message = input.value.trim();
        if (!message) return;

        appendUserMessage(message);
        input.value = "";
        sendButton.disabled = true;
        var typingBubble = appendTypingIndicator();

        var conversationId = conversationIdField.value || null;

        fetch("/Chat/Send", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ conversationId: conversationId, message: message })
        })
            .then(function (r) {
                if (!r.ok) throw new Error("Chat request failed (" + r.status + ")");
                return r.json();
            })
            .then(function (response) {
                typingBubble.parentElement.remove();
                conversationIdField.value = response.conversationId;
                setUrlConversationId(response.conversationId);
                appendAssistantAnswer(response);
            })
            .catch(function (err) {
                typingBubble.parentElement.remove();
                appendBubble("assistant", "<p>" + escapeHtml(err.message) + "</p>", "chat-bubble--error");
            })
            .finally(function () {
                sendButton.disabled = false;
                input.focus();
            });
    }

    sendButton.addEventListener("click", send);
    input.addEventListener("keydown", function (e) {
        if (e.key === "Enter") send();
    });
})();
