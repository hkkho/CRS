// @vitest-environment jsdom
import { expect, it, vi } from "vitest";
import { CustomPhysicsView } from "./CustomPhysicsView";

it("hydrates a checkpoint draft, resets to defaults, and submits only changed values", () => {
  const build = vi.fn();
  const editor = new CustomPhysicsView(build);
  editor.element.close = vi.fn();
  document.body.append(editor.element);
  const field = (name: string) => editor.element.querySelector<HTMLInputElement>(`[name="${name}"]`)!;
  const submit = () => editor.element.querySelector("form")!.dispatchEvent(new Event("submit", { cancelable: true }));
  const power = "practice.thermal_power_multiplier";
  const fuel = "coefficient_tables[0].rows[1].energy_per_fission_j";
  field("seed").value = "1001";
  editor.setDraft({ [power]: 0.98 });
  expect(field(power).valueAsNumber).toBe(0.98);
  editor.element.querySelector<HTMLButtonElement>("[data-defaults]")!.click();
  expect(field(power).valueAsNumber).toBe(1);
  field(fuel).value = "3.2e-11";
  submit();
  expect(build).toHaveBeenCalledExactlyOnceWith(1001, { [fuel]: 3.2e-11 });
  editor.element.remove();
});

it("submits static absorbers and feedback with unchanged defaults omitted", () => {
  const build = vi.fn();
  const editor = new CustomPhysicsView(build);
  editor.element.close = vi.fn();
  editor.element.querySelector<HTMLInputElement>("[name=seed]")!.value = "1001";
  const edits = {
    "practice.left_rod_fraction": 0.25, "practice.right_rod_fraction": 0.125,
    "practice.fuel_temperature_feedback": 1, "practice.moderator_density_feedback": 1,
    "practice.moderator_poison_per_m": 0.00001,
  };
  editor.setDraft(edits);
  editor.element.querySelector("form")!.dispatchEvent(new Event("submit", { cancelable: true }));
  expect(build).toHaveBeenCalledExactlyOnceWith(1001, edits);
});

it("keeps the two feedback models mutually exclusive and submits independent grid axes", () => {
  const build = vi.fn();
  const editor = new CustomPhysicsView(build);
  editor.element.close = vi.fn();
  editor.element.querySelector<HTMLInputElement>("[name=seed]")!.value = "1001";
  const grid = {
    "practice.grid_fuel_double_k": 965.2,
    "practice.grid_density_zero": 1.004,
    "practice.grid_density_double": 0.996,
  };
  const submit = () => editor.element.querySelector("form")!.dispatchEvent(new Event("submit", { cancelable: true }));
  editor.setDraft({ ...grid, "practice.fuel_temperature_feedback": 1 });
  submit();
  expect(build).not.toHaveBeenCalled();
  expect(editor.element.querySelector("[data-status]")!.textContent).toContain("illustrative response");
  editor.setDraft(grid);
  submit();
  expect(build).toHaveBeenCalledExactlyOnceWith(1001, grid);
});

it("restores and submits the DRAGON profile and resets the library selector", () => {
  const build = vi.fn();
  const editor = new CustomPhysicsView(build);
  editor.element.close = vi.fn();
  editor.element.querySelector<HTMLInputElement>("[name=seed]")!.value = "1001";
  const edits = { "practice.bundle37_branch": 1, "practice.bundle37_fuel_zero_k": 800 };
  editor.setDraft(edits);
  const branch = editor.element.querySelector<HTMLSelectElement>('[name="practice.bundle37_branch"]')!;
  expect(branch.options).toHaveLength(30);
  expect(branch.value).toBe("1");
  editor.element.querySelector("form")!.dispatchEvent(new Event("submit", { cancelable: true }));
  expect(build).toHaveBeenCalledExactlyOnceWith(1001, edits);
  editor.element.querySelector<HTMLButtonElement>("[data-defaults]")!.click();
  expect(branch.value).toBe("0");
  editor.element.querySelector<HTMLButtonElement>("[data-bundle-example]")!.click();
  expect(branch.value).toBe("1");
  expect(editor.element.querySelector<HTMLInputElement>('[name="practice.thermal_power_multiplier"]')!.value).toBe("1");
  expect(editor.element.querySelector<HTMLInputElement>('[name="practice.bundle37_density_zero"]')!.value).toBe("1087");
  branch.value = "5";
  branch.dispatchEvent(new Event("change"));
  editor.element.querySelector("form")!.dispatchEvent(new Event("submit", { cancelable: true }));
  expect(build).toHaveBeenLastCalledWith(1001, {
    "practice.bundle37_branch": 5,
  });
});
