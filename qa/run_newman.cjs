const path = require("node:path");

const newman = require(path.resolve(process.env.QA_NEWMAN_DIR, "node_modules/newman"));
const collection = path.resolve(process.argv[2]);
const values = [
  { key: "baseUrl", value: process.env.QA_BASE_URL + "/api" },
  { key: "mailpitUrl", value: process.env.QA_MAILPIT_URL },
  { key: "adminUsername", value: process.env.QA_ADMIN_USER },
  { key: "adminPassword", value: process.env.QA_ADMIN_PASSWORD },
];

newman.run({ collection, environment: { values }, reporters: [], timeoutRequest: 20000 }, (error, summary) => {
  if (!summary?.run) {
    console.error(path.basename(collection), "no pudo iniciar");
    process.exitCode = 1;
    return;
  }
  const { stats, failures } = summary.run;
  console.log(path.basename(collection),
    `${stats.requests.total} solicitudes, ${stats.assertions.total} aserciones, ${failures.length} fallos`);
  if (failures.length) {
    console.error("Primera solicitud con fallo:", failures[0].source?.name,
      failures[0].error?.test ?? failures[0].error?.name);
  }
  process.exitCode = Number(Boolean(error || failures.length || !stats.assertions.total));
});
