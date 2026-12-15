(function () {
  function client(base) {
    var root = (base || "").replace(/\/$/, "");

    function init(options) {
      var headers = Object.assign({}, options && options.headers);
      return Object.assign({}, options, {
        headers: headers,
        targetAddressSpace: "loopback",
      });
    }

    async function json(path, options) {
      var res;
      try {
        res = await fetch(root + path, init(options));
      } catch (e) {
        throw new Error("O agente local não está aberto nesta máquina.");
      }
      var body = null;
      try { body = await res.json(); } catch (e) { body = null; }
      if (!res.ok) throw new Error((body && body.error) || ("Falhou (" + res.status + ")"));
      return body;
    }

    return {
      health: function () { return json("/api/health"); },
      scanners: function () { return json("/api/scanners"); },
      start: function (scan) {
        return json("/api/scans", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(scan),
        });
      },
      job: function (id) { return json("/api/scans/" + id); },
      cancel: function (id) {
        return fetch(root + "/api/scans/" + id, init({ method: "DELETE" }));
      },
      pageUrl: function (id, number) {
        return root + "/api/scans/" + id + "/pages/" + number;
      },
      async pdfBlob(id) {
        var res = await fetch(root + "/api/scans/" + id + "/document", init());
        if (!res.ok) throw new Error("Não foi possível montar o PDF.");
        return res.blob();
      },
      async upload(id, target) {
        var blob = await this.pdfBlob(id);
        var body = new FormData();
        body.append(target.field || "file", blob, "digitalizacao.pdf");
        var headers = {};
        if (target.token) {
          headers.Authorization = /^bearer\s/i.test(target.token) ? target.token : "Bearer " + target.token;
        }
        var res = await fetch(target.url, { method: "POST", body: body, headers: headers });
        var text = await res.text();
        if (!res.ok) throw new Error(text || ("A API respondeu " + res.status));
        return { status: res.status, body: text };
      },
      async watch(id, onJob) {
        for (;;) {
          var job = await this.job(id);
          if (onJob) onJob(job);
          if (job.status !== "running") return job;
          await new Promise(function (r) { setTimeout(r, 700); });
        }
      },
    };
  }

  window.Scanner = { client: client };
})();
