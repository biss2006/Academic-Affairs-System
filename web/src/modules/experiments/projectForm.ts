import { projectNameLines } from "./projectNames";

export function newProjectForm() {
  return {
    teachingTaskIds: [] as string[],
    scheduleEntryId: "",
    code: "",
    name: "",
    projectNames: "",
    nameMode: "Sequence",
    projectCount: 1,
    arrangementMode: "Centralized",
    description: "",
    requirements: "",
    dates: [] as string[],
    selectionTimes: [] as string[],
  };
}

type ProjectForm = ReturnType<typeof newProjectForm>;

export function projectSubmission(projectForm: ProjectForm, editing: boolean, correcting: boolean) {
  const names = projectNameLines(projectForm.projectNames);
  const hasValidName =
    correcting || editing
      ? !!projectForm.name.trim()
      : projectForm.nameMode === "InputNames"
        ? names.length > 0
        : !!projectForm.name.trim();
  if (
    (!correcting &&
      !projectForm.teachingTaskIds.length) ||
    (editing &&
      projectForm.arrangementMode === "Centralized" &&
      !projectForm.scheduleEntryId) ||
    !projectForm.code.trim() ||
    !hasValidName ||
    projectForm.dates?.length !== 2 ||
    (projectForm.arrangementMode === "SelfScheduled" &&
      projectForm.selectionTimes?.length !== 2)
  ) {
    return;
  }
  const payload = {
    teachingTaskId: projectForm.teachingTaskIds[0],
    scheduleEntryId: projectForm.scheduleEntryId || null,
    code: projectForm.code,
    name:
      projectForm.nameMode === "InputNames" && !editing
        ? names[0]
        : projectForm.name,
    projectCount:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.nameMode === "InputNames"
          ? names.length
          : projectForm.projectCount
        : 1,
    arrangementMode: projectForm.arrangementMode,
    description: projectForm.description || null,
    requirements: projectForm.requirements || null,
    startDate: projectForm.dates[0],
    endDate: projectForm.dates[1],
    selectionStartsAt:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.selectionTimes[0] || null
        : null,
    selectionEndsAt:
      projectForm.arrangementMode === "SelfScheduled"
        ? projectForm.selectionTimes[1] || null
        : null,
  };
  return { payload, names };
}
