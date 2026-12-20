"""Regression checks for CI coverage guards; no ERP or database execution."""
import copy
import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import backend_tests as ci


class CoverageTests(unittest.TestCase):
    def setUp(self):
        self.groups = ci.load_groups()
        self.classes = [c for g in self.groups if g["project"] == ci.INFRA for c in g["classes"]]
        self.tests = [c + ".Test" for c in self.classes if c != ci.GOLDEN]
        self.tests += [ci.GOLDEN + f".Golden{i}" for i in range(6)]

    def validate_manifest(self, groups):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "groups.json"
            path.write_text(json.dumps({"groups": groups}), encoding="utf-8")
            with patch.object(ci, "MANIFEST", path):
                return ci.load_groups()

    def test_manifest_covers_each_project_and_class_once(self):
        ci.verify_inventory(self.tests, self.groups)
        self.assertEqual(len(self.classes), len(set(self.classes)))
        self.assertEqual(len(self.groups), 16)

    def test_new_class_requires_explicit_assignment(self):
        with self.assertRaisesRegex(ValueError, "unassigned"):
            ci.verify_inventory(self.tests + [ci.INFRA + ".NewTests.Test"], self.groups)

    def test_removed_class_rejects_stale_manifest(self):
        with self.assertRaisesRegex(ValueError, "obsolete"):
            ci.verify_inventory(self.tests[1:], self.groups)

    def test_golden_count_must_be_six(self):
        with self.assertRaisesRegex(ValueError, "exactly six"):
            ci.verify_inventory(self.tests[:-1], self.groups)

    def test_duplicate_assignment_is_rejected(self):
        groups = copy.deepcopy(self.groups)
        groups[-2]["classes"].append(groups[-1]["classes"][0])
        with self.assertRaises(ValueError):
            self.validate_manifest(groups)

    def test_missing_project_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "projects"):
            self.validate_manifest(self.groups[1:])

    def test_unfiltered_project_cannot_have_an_extra_job(self):
        groups = copy.deepcopy(self.groups)
        groups.append(dict(groups[0], id="domain-copy"))
        with self.assertRaisesRegex(ValueError, "unfiltered exactly once"):
            self.validate_manifest(groups)

    def test_golden_cannot_run_on_linux(self):
        groups = copy.deepcopy(self.groups)
        groups[-1]["runner"] = "ubuntu-latest"
        with self.assertRaisesRegex(ValueError, "Wrong runner"):
            self.validate_manifest(groups)

    def test_filter_uses_class_boundary(self):
        self.assertEqual(ci.test_filter({"classes": ["A.B.Class", "A.B.Other"]}),
                         "FullyQualifiedName~A.B.Class.|FullyQualifiedName~A.B.Other.")

    def test_discovery_rejects_empty_and_custom_display_names(self):
        for output in ["", "The following Tests are available:\n", "The following Tests are available:\n custom"]:
            with self.assertRaises(ValueError):
                ci.parse_discovery(output)

    def test_discovery_preserves_theory_cases(self):
        names = ["ERP.Tests.Class.Method(value: 1)", "ERP.Tests.Class.Method(value: 2)"]
        self.assertEqual(ci.parse_discovery("The following Tests are available:\n    " +
                                          "\n    ".join(names)), names)

    def test_random_member_data_does_not_change_method_identity(self):
        self.assertEqual(ci.method_name('ERP.Tests.Class.Test(id: "first-guid")'),
                         ci.method_name('ERP.Tests.Class.Test(id: "second-guid")'))


class ApiPartitionTests(unittest.TestCase):
    def setUp(self):
        self.groups = ci.load_groups()
        self.api = [g for g in self.groups if g["project"] == ci.API]
        self.classes = [c for g in self.api for c in g["classes"]]
        self.tests = [c + ".Test(value: 1)" for c in self.classes] + [c + ".Other" for c in self.classes]

    def validate_manifest(self, groups):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "groups.json"
            path.write_text(json.dumps({"groups": groups}), encoding="utf-8")
            with patch.object(ci, "MANIFEST", path):
                return ci.load_groups()

    def test_api_runs_in_four_linux_groups_covering_each_class_once(self):
        self.assertEqual([g["id"] for g in self.api], ["api-01", "api-02", "api-03", "api-04"])
        self.assertTrue(all(g["runner"] == "ubuntu-latest" for g in self.api))
        self.assertEqual(len(self.classes), len(set(self.classes)))
        ci.verify_inventory(self.tests, self.groups, ci.API)

    def test_api_inventory_rejects_unassigned_and_obsolete_classes(self):
        with self.assertRaisesRegex(ValueError, "unassigned"):
            ci.verify_inventory(self.tests + [ci.API + ".NewTests.Test"], self.groups, ci.API)
        with self.assertRaisesRegex(ValueError, "obsolete"):
            ci.verify_inventory([t for t in self.tests if not t.startswith(self.classes[0] + ".")],
                                self.groups, ci.API)

    def test_api_inventory_does_not_require_golden_tests(self):
        ci.verify_inventory(self.tests, self.groups, ci.API)
        with self.assertRaisesRegex(ValueError, "exactly six"):
            ci.verify_inventory([c + ".Test" for g in self.groups if g["project"] == ci.INFRA
                                 for c in g["classes"]], self.groups, ci.INFRA)

    def test_api_class_in_two_groups_is_rejected(self):
        groups = copy.deepcopy(self.groups)
        target = next(g for g in groups if g["id"] == "api-02")
        target["classes"].append(self.api[0]["classes"][0])
        with self.assertRaisesRegex(ValueError, "multiple groups"):
            self.validate_manifest(groups)

    def test_api_cannot_also_run_unfiltered_or_in_an_empty_group(self):
        for extra in [{"id": "api", "project": ci.API, "runner": "ubuntu-latest"},
                      {"id": "api-05", "project": ci.API, "runner": "ubuntu-latest", "classes": []}]:
            with self.subTest(extra=extra["id"]), self.assertRaisesRegex(ValueError, "Empty partitioned"):
                self.validate_manifest(copy.deepcopy(self.groups) + [extra])

    def test_class_must_belong_to_its_group_project(self):
        for project, cls in [(ci.API, ci.INFRA + ".Some.Tests"), (ci.INFRA, ci.API + ".Some.Tests"),
                             (ci.API, ci.API + ".Bad-Name")]:
            groups = copy.deepcopy(self.groups)
            next(g for g in groups if g["project"] == project and g["runner"] == "ubuntu-latest")["classes"].append(cls)
            with self.subTest(cls=cls), self.assertRaisesRegex(ValueError, "Invalid class"):
                self.validate_manifest(groups)

    def test_unpartitioned_projects_still_run_unfiltered_exactly_once(self):
        groups = copy.deepcopy(self.groups)
        groups[0]["classes"] = ["ERP.Domain.Tests.Some"]
        with self.assertRaisesRegex(ValueError, "unfiltered exactly once"):
            self.validate_manifest(groups)

    def test_matrix_keeps_windows_only_for_golden(self):
        env = {k: v for k, v in ci.os.environ.items() if k != "GITHUB_OUTPUT"}
        out = ci.subprocess.run([ci.sys.executable, str(Path(ci.__file__)), "--matrix"], env=env,
                                capture_output=True, text=True, check=True).stdout
        matrix = json.loads(out)["include"]
        self.assertEqual(len(matrix), 16)
        self.assertEqual([m["group"] for m in matrix if m["runner"] == "windows-latest"], ["ride-golden"])

    def run_group(self, group_id, discovery, filtered):
        calls = []

        def fake(args, output, stage, timings):
            calls.append((stage, args))
            listing = filtered if "--filter" in args else discovery
            return "The following Tests are available:\n    " + "\n    ".join(listing)

        group = next(g for g in self.groups if g["id"] == group_id)
        with tempfile.TemporaryDirectory() as tmp, patch.object(ci, "command", fake), \
                patch.object(ci.sys, "platform", "linux"), contextlib.redirect_stdout(io.StringIO()):
            ci.run(group, self.groups, Path(tmp), "Release", True, False)
            inventory = json.loads((Path(tmp) / "inventory.json").read_text(encoding="utf-8"))
        return calls, inventory

    def test_api_group_runs_exactly_its_filter_with_hang_diagnostics(self):
        group = next(g for g in self.groups if g["id"] == "api-03")
        selected = [t for t in self.tests if ci.test_class(t) in group["classes"]]
        calls, inventory = self.run_group("api-03", self.tests, selected)
        self.assertEqual(inventory["selected"], selected)
        test_args = dict(calls)["test"]
        self.assertEqual(test_args[test_args.index("--filter") + 1], ci.test_filter(group))
        self.assertEqual(test_args[test_args.index("--blame-hang-timeout") + 1], "5m")
        self.assertIn("--blame-hang", test_args)

    def test_non_api_groups_keep_the_previous_vstest_arguments(self):
        infra = [c + ".Test" for g in self.groups if g["project"] == ci.INFRA
                 for c in g["classes"] if c != ci.GOLDEN] + [ci.GOLDEN + f".Golden{i}" for i in range(6)]
        for group_id, discovery, platform in [("infrastructure-01", infra, "linux"),
                                              ("ride-golden", infra, "win32"),
                                              ("domain", ["ERP.Domain.Tests.Some.Test"], "linux")]:
            group = next(g for g in self.groups if g["id"] == group_id)
            filtered = [t for t in discovery if ci.test_class(t) in group.get("classes", [])]
            calls = []

            def fake(args, output, stage, timings):
                calls.append((stage, args))
                return "The following Tests are available:\n    " + "\n    ".join(
                    filtered if "--filter" in args else discovery)

            with self.subTest(group=group_id), tempfile.TemporaryDirectory() as tmp, \
                    patch.object(ci, "command", fake), patch.object(ci.sys, "platform", platform), \
                    contextlib.redirect_stdout(io.StringIO()):
                ci.run(group, self.groups, Path(tmp), "Release", True, False)
                test_args = dict(calls)["test"]
                self.assertFalse([a for a in test_args if a.startswith("--blame")], test_args)
                self.assertIn("trx;LogFileName=tests.trx", test_args)

    def test_api_group_rejects_a_filter_that_differs_from_the_inventory(self):
        group = next(g for g in self.groups if g["id"] == "api-01")
        selected = [t for t in self.tests if ci.test_class(t) in group["classes"]]
        for filtered in [selected[1:], selected + [self.tests[-1]]]:
            with self.subTest(size=len(filtered)), self.assertRaisesRegex(ValueError, "filter differs"):
                self.run_group("api-01", self.tests, filtered)

    def test_api_group_rejects_inventory_drift_before_running(self):
        with self.assertRaisesRegex(ValueError, "unassigned"):
            self.run_group("api-02", self.tests + [ci.API + ".Unlisted.Test"], self.tests)


class ContainerImageTests(unittest.TestCase):
    def test_images_match_the_builders_and_testcontainers_ryuk(self):
        expected = ["postgres:16-alpine", "redis:7-alpine", "testcontainers/ryuk:0.9.0"]
        self.assertEqual(ci.container_images(ci.API), expected)
        self.assertEqual(ci.container_images(ci.INFRA), expected)
        self.assertEqual(ci.container_images("ERP.Application.Tests"),
                         ["postgres:16-alpine", "testcontainers/ryuk:0.9.0"])
        for project in ["ERP.Domain.Tests", "ERP.Architecture.Tests"]:
            self.assertEqual(ci.container_images(project), [])

    def test_every_group_preloads_its_project_images_and_windows_none(self):
        for group in ci.load_groups():
            expected = [] if group["runner"] == "windows-latest" else ci.container_images(group["project"])
            self.assertEqual(ci.group_images(group), expected, group["id"])
        self.assertEqual(ci.group_images({"runner": "windows-latest", "project": ci.INFRA}), [])

    def fake_project(self, source, version="4.3.0"):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        project = Path(tmp.name) / "backend/src/X.Tests"
        project.mkdir(parents=True)
        (project / "X.Tests.csproj").write_text(
            f'<Project><ItemGroup><PackageReference Include="Testcontainers.PostgreSql" Version="{version}" />'
            '</ItemGroup></Project>', encoding="utf-8")
        (project / "Fixture.cs").write_text(source, encoding="utf-8")
        return patch.object(ci, "ROOT", Path(tmp.name))

    def test_builder_without_explicit_image_fails_closed(self):
        with self.fake_project("var c = new PostgreSqlBuilder().WithDatabase(\"x\").Build();"):
            with self.assertRaisesRegex(ValueError, "without an explicit image"):
                ci.container_images("X.Tests")

    def test_unknown_testcontainers_version_fails_closed(self):
        with self.fake_project('var c = new PostgreSqlBuilder().WithImage("postgres:17").Build();', "9.9.9"):
            with self.assertRaisesRegex(ValueError, "Unknown Ryuk image"):
                ci.container_images("X.Tests")

    def test_pull_retries_transient_registry_errors_then_succeeds(self):
        results = iter([(1, "HTTP 500"), (1, "HTTP 504"), (0, "")])
        calls, waits = [], []

        def run(args, **kwargs):
            calls.append(args)
            code, err = next(results)
            return ci.subprocess.CompletedProcess(args, code, "", err)

        with contextlib.redirect_stdout(io.StringIO()):
            ci.pull_images(["postgres:16-alpine"], run=run, sleep=waits.append)
        self.assertEqual(len(calls), 3)
        self.assertEqual(waits, [5, 10])
        self.assertEqual(calls[0], ["docker", "pull", "--quiet", "postgres:16-alpine"])

    def test_pull_reports_an_external_failure_after_bounded_attempts(self):
        calls, waits = [], []

        def run(args, **kwargs):
            calls.append(args)
            return ci.subprocess.CompletedProcess(args, 1, "", "received unexpected HTTP status: 500")

        with contextlib.redirect_stdout(io.StringIO()), \
                self.assertRaisesRegex(RuntimeError, "External registry failure.*after 5 attempts.*HTTP status: 500"):
            ci.pull_images(["testcontainers/ryuk:0.9.0", "redis:7-alpine"], run=run, sleep=waits.append)
        self.assertEqual(len(calls), ci.PULL_ATTEMPTS)
        self.assertEqual(waits, [5, 10, 20, 40])

    def fake_clock(self):
        state = {"now": 1000.0}
        return state, (lambda: state["now"])

    def test_timed_out_attempt_is_retried_and_recovers(self):
        state, clock = self.fake_clock()
        timeouts, waits = [], []

        def run(args, **kwargs):
            timeouts.append(kwargs["timeout"])
            state["now"] += kwargs["timeout"] if len(timeouts) == 1 else 3
            if len(timeouts) == 1:
                raise ci.subprocess.TimeoutExpired(args, kwargs["timeout"])
            return ci.subprocess.CompletedProcess(args, 0, "", "")

        def sleep(seconds):
            waits.append(seconds)
            state["now"] += seconds

        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            ci.pull_images(["postgres:16-alpine"], run=run, sleep=sleep, clock=clock)
        self.assertEqual(timeouts, [ci.PULL_ATTEMPT_TIMEOUT, ci.PULL_ATTEMPT_TIMEOUT])
        self.assertEqual(waits, [5])
        self.assertIn("timed out after 120s", out.getvalue())
        self.assertIn("Preloaded postgres:16-alpine", out.getvalue())

    def test_repeated_timeouts_exhaust_the_total_budget_and_fail_closed(self):
        state, clock = self.fake_clock()
        timeouts = []

        def run(args, **kwargs):
            timeouts.append(kwargs["timeout"])
            state["now"] += kwargs["timeout"]
            raise ci.subprocess.TimeoutExpired(args, kwargs["timeout"])

        def sleep(seconds):
            state["now"] += seconds

        with contextlib.redirect_stdout(io.StringIO()), \
                self.assertRaisesRegex(RuntimeError, "External registry failure: preload budget of 300s exhausted"):
            ci.pull_images(["postgres:16-alpine"], run=run, sleep=sleep, clock=clock)
        # 120 + 5 + 120 + 10 leaves 45 s: the third attempt is capped by the remaining budget.
        self.assertEqual(timeouts, [120, 120, 45])
        self.assertLessEqual(state["now"] - 1000.0, ci.PULL_BUDGET)

    def test_budget_spent_on_one_image_stops_before_the_next(self):
        state, clock = self.fake_clock()
        pulled = []

        def run(args, **kwargs):
            pulled.append(args[-1])
            state["now"] += ci.PULL_BUDGET
            return ci.subprocess.CompletedProcess(args, 0, "", "")

        with contextlib.redirect_stdout(io.StringIO()), \
                self.assertRaisesRegex(RuntimeError, "budget.*exhausted while pulling redis:7-alpine"):
            ci.pull_images(["postgres:16-alpine", "redis:7-alpine"], run=run, sleep=lambda s: None, clock=clock)
        self.assertEqual(pulled, ["postgres:16-alpine"])

    def test_timeouts_until_the_attempt_limit_fail_closed(self):
        state, clock = self.fake_clock()

        def run(args, **kwargs):
            state["now"] += 1
            raise ci.subprocess.TimeoutExpired(args, 1)

        with contextlib.redirect_stdout(io.StringIO()), \
                self.assertRaisesRegex(RuntimeError, "after 5 attempts.*timed out"):
            ci.pull_images(["redis:7-alpine"], run=run, sleep=lambda s: None, clock=clock)


class ReportTests(unittest.TestCase):
    def setUp(self):
        env = patch.dict(ci.os.environ, {"GITHUB_STEP_SUMMARY": ""})
        env.start()
        self.addCleanup(env.stop)
        quiet = contextlib.redirect_stdout(io.StringIO())
        quiet.__enter__()
        self.addCleanup(quiet.__exit__, None, None, None)

    def results(self, path, outcomes, expected):
        (path / "inventory.json").write_text(json.dumps({"group": "example", "selected": expected}), encoding="utf-8")
        (path / "timings.json").write_text('{"test": 2.5}', encoding="utf-8")
        (path / "run-state.json").write_text('{"completed": true}', encoding="utf-8")
        rows = "".join(f'<UnitTestResult testId="{i}" testName="ERP.Tests.Class.Test" duration="00:00:01" outcome="{o}" />'
                       for i, o in enumerate(outcomes))
        definitions = "".join(f'<UnitTest id="{i}"><TestMethod className="ERP.Tests.Class" name="Test" /></UnitTest>'
                              for i in range(len(outcomes)))
        (path / "tests.trx").write_text('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
                                       f'<Results>{rows}</Results><TestDefinitions>{definitions}</TestDefinitions></TestRun>', encoding="utf-8")

    def test_missing_trx_is_failure_and_produces_summary(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            (path / "timings.json").write_text("{}", encoding="utf-8")
            with self.assertRaises(ValueError):
                ci.report({"id": "example"}, path)
            self.assertIn("INCOMPLETE", (path / "summary.md").read_text(encoding="utf-8"))

    def test_partial_theory_execution_is_rejected(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            self.results(path, ["Passed"], ["ERP.Tests.Class.Test(value: 1)", "ERP.Tests.Class.Test(value: 2)"])
            with self.assertRaisesRegex(ValueError, "coverage"):
                ci.read_results(path)

    def test_failed_or_skipped_results_never_pass(self):
        for outcome in ["Failed", "NotExecuted"]:
            with self.subTest(outcome=outcome), tempfile.TemporaryDirectory() as tmp:
                path = Path(tmp)
                self.results(path, [outcome], ["ERP.Tests.Class.Test"])
                with self.assertRaisesRegex(ValueError, "Failed, skipped"):
                    ci.report({"id": "example"}, path)

    def test_complete_passing_results_publish_timings(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            self.results(path, ["Passed"], ["ERP.Tests.Class.Test"])
            ci.report({"id": "example"}, path)
            self.assertIn("2.500", (path / "summary.md").read_text(encoding="utf-8"))

    def test_stale_passing_trx_cannot_hide_an_interrupted_run(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            self.results(path, ["Passed"], ["ERP.Tests.Class.Test"])
            (path / "run-state.json").write_text('{"completed": false}', encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "stale TRX"):
                ci.report({"id": "example"}, path)


if __name__ == "__main__":
    unittest.main()
