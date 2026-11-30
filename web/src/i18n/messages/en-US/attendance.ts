export default {
  examEligibility: {
    title: "Exam eligibility review", confirm: "Confirm exam eligibility", cancelPrompt: "{name}: cancel exam eligibility (retake required, no makeup exam). Enter a reason:", exemptPrompt: "{name}: exempt or restore exam eligibility. Enter a reason:", commentRequired: "Enter a reason", saved: "Saved", periodPrompt: "Enter the number of class periods (1–24):", editPeriods: "Edit class periods", periodError: "Enter an integer from 1 to 24", periodEdit: "Periods: {count} (edit)", periods: "Class periods", explanation: "Only submitted attendance counts. The teacher reviews students with more than 3 absent periods or leave exceeding two thirds of planned course hours. A disqualified student cannot sit the exam or a makeup exam and must retake the course.", hours: "Absent / leave / total hours", cancelled: "Disqualified", exempted: "Exempted", pending: "Awaiting review", normal: "Normal", cancel: "Disqualify", restore: "Exempt / restore"
  },
  teacherAttendanceScript: {
    present: "Present",
    absent: "Absent",
    late: "Late",
    leave: "Leave",
    excused: "Excused",
    locationAccessWasDeniedAllowPreciseLocationForThisAppInSystemSettings:
      "Location access was denied. Allow precise location for this app in system settings.",
    locationIsUnavailableCheckYourPhoneSLocationServicesAndTryAgain:
      "Location is unavailable. Check your phone's location services and try again.",
    locationIsUnavailableOnThisComputerUseTheTeacherMobileAppToStartLocationCheckIn:
      "Location is unavailable on this computer. Use the teacher mobile app to start location check-in.",
    locationAccessWasDeniedAllowThisSiteToUseLocationInYourBrowser:
      "Location access was denied. Allow this site to use location in your browser.",
    locationRequestTimedOutMoveToALocationWithABetterSignalAndTryAgain:
      "Location request timed out. Move to a location with a better signal and try again.",
    locationIsUnavailableCheckYourSystemLocationServices:
      "Location is unavailable. Check your system location services.",
    attendanceSheetCreated: "Attendance sheet created",
    checkInStarted: "Check-in started",
    qrCodeCheckIn: "QR code check-in",
    locationCheckIn: "Location check-in",
    teacherRollCall: "Teacher roll call",
    checkInHasEnded: "Check-in has ended",
    sharedDevice: "Shared device",
    frequentAttempts: "Frequent attempts",
    repeatedFailures: "Repeated failures",
    missingDeviceID: "Missing device ID",
    browser: "Browser",
    unknownDevice: "Unknown device",
    afterEndingCheckInStudentsCanNoLongerCheckInByQRCodeOrLocationTeachersCanStillAdjustTheList:
      "After ending check-in, students can no longer check in by QR code or location. Teachers can still adjust the list.",
    endCheckInEarly: "End check-in early",
    endCheckIn: "End check-in",
    continueCheckIn: "Continue check-in",
    deleteAttendanceSheet: "Delete attendance sheet",
    delete: "Delete",
    cancel: "Cancel",
    unknown: "Unknown",
    notAvailable: "Not available",
    attendanceStatus: "Attendance status",
    attendanceRate: "Attendance rate",
    countdown: "Ends in {minutes}m {seconds}s",
    validSeconds: "Valid for {seconds} seconds",
    deleteQuestion: "Delete attendance sheet “{name}”?",
    updated: "Updated {count} attendance records from Excel",
    sheetFile: "attendance-{name}.xlsx",
    statisticsFile: "attendance-statistics-{number}.xlsx",
    chartCount: "records",
  },
  teacherAttendanceTemplate: {
    checkInInProgress: "Check-in in progress",
    unknown: "Unknown",
    forExampleWeek3RollCall: "For example: Week 3 roll call",
    teacherRollCall: "Teacher roll call",
    confirmIndividuallyChangesAreAllowed:
      "Confirm individually; changes are allowed",
    qrCheckIn: "QR check-in",
    displayAQRCodeForStudentsToSignIn:
      "Display a QR code for students to sign in",
    locationCheckIn: "Location check-in",
    checkInWithinTheSpecifiedRadius: "Check in within the specified radius",
    m: "m",
    useTheTeacherSCurrentLocationAsTheCheckInPoint:
      "Use the teacher’s current location as the check-in point",
    allowPreciseLocationAccessBeforeCreating:
      "Allow precise location access before creating",
    ifThisComputerHasNoLocationServiceUseTheTeacherMobileApp:
      "If this computer has no location service, use the teacher mobile app",
    getLocation: "Get location",
    refreshLocation: "Refresh location",
    createAttendanceSheet: "Create attendance sheet",
    startCheckInNow: "Start check-in now",
    thisCheckInHasEnded: "This check-in has ended",
    theQRCodeRefreshesEvery10SecondsExpiredScreenshotsAndOldLinksCannotBeUsed:
      "The QR code refreshes every 10 seconds; expired screenshots and old links cannot be used.",
    endCheckInEarly: "End check-in early",
    done: "Done",
    attendanceStatusDistribution: "Attendance status distribution",
    attendanceRateBySession: "Attendance rate by session",
    shownInAttendanceDateOrder: "Shown in attendance-date order",
    noStatisticsAvailableYet: "No statistics available yet",
    statusDistributionAndAttendanceTrendsAppearAfterTheFirstSheetIsSubmitted:
      "Status distribution and attendance trends appear after the first sheet is submitted.",
    studentAttendanceDetails: "Student attendance details",
    countTeachingClasses: "{count} teaching classes",
    termStudentsStudentsSheetsAttendanceSheetsArchived:
      "{term} · {students} students · {sheets} attendance sheets{archived}",
    archived: " · Archived",
    taskCountStudents: "{task} · {count} students",
    countStudentsCheckedIn: "/ {count} students checked in",
    validWithinRadiusMOfTheCheckInPoint:
      " · Valid within {radius} m of the check-in point",
    riskStudentsHaveCheckInRiskSignalsIncludingSharedSharingDevices:
      "{risk} students have check-in risk signals, including {shared} sharing devices",
    presentPresentAbsentAbsentLateLateLeaveLeaveExemptExcused:
      "Present {present} · Absent {absent} · Late {late} · Leave {leave} · Exempt {excused}",
    distanceMFromCheckInPoint: "{distance} m from check-in point",
    deviceDevice: " · Device {device}",
    countStudentsShareThisIP: " · {count} students share this IP",
    attemptsAttemptsFailedFailed: "{attempts} attempts, {failed} failed",
    labelCountRecords: "{label}: {count} records",
    countRecordsTotal: "{count} records total",
    showingShownTotalStudentsLowestAttendanceFirst:
      "Showing {shown} / {total} students, lowest attendance first",
    locatedAccuracyApproximatelyAccuracyM:
      "Located, accuracy approximately {accuracy} m",
    dynamicQRCodeRemaining: "Dynamic QR code · {remaining}",
  },
  studentAttendanceExtra: {
    appealPending: "Appeal pending",
    approved: "Approved",
    rejected: "Rejected",
    scanTheClassroomCheckInQRCodeShownByTheTeacher:
      "Scan the classroom check-in QR code shown by the teacher",
    cancelScan: "Cancel scan",
    turnOffFlashlight: "Turn off flashlight",
    turnOnFlashlight: "Turn on flashlight",
    checkInEnded: "Check-in ended",
    endsInMinutesMSecondsS: "Ends in {minutes}m {seconds}s",
    youHaveAlreadyCheckedIn: "You have already checked in",
    checkInSuccessful: "Check-in successful",
    checkInSuccessfulApproximatelyDistanceMFromTheCheckInPoint:
      "Check-in successful, approximately {distance} m from the check-in point",
    locationPermissionDeniedAllowPreciseLocationAccessInSystemSettings:
      "Location permission denied. Allow precise location access in system settings.",
    locationPermissionDeniedAllowThisSiteToAccessYourLocationInTheBrowser:
      "Location permission denied. Allow this site to access your location in the browser.",
    locationRequestTimedOutMoveToAnAreaWithABetterSignalAndTryAgain:
      "Location request timed out. Move to an area with a better signal and try again.",
    unableToGetYourLocationCheckYourPhoneSLocationServicesAndTryAgain:
      "Unable to get your location. Check your phone’s location services and try again.",
    notAvailable: "Not available",
    qrCheckIn: "QR check-in",
    checkedInAtTime: "Checked in at {time}",
    checkedIn: "Checked in",
    confirmCheckIn: "Confirm check-in",
    withinRadiusM: "Within {radius} m",
    checkInWithLocation: "Check in with location",
    coursesCoursesSessionsAttendanceSessions:
      "{courses} courses · {sessions} attendance sessions",
    teacherNotRecorded: "Teacher not recorded",
    attendedRequiredSessionsAttended:
      "{attended} / {required} sessions attended",
  },
  attendanceBatch: {
    myAttendance: "My attendance",
    checkInByQRCodeOrLocationAndViewSubmittedAttendanceRecords:
      "Check in by QR code or location and view submitted attendance records.",
    qrCheckIn: "QR check-in",
    awaitingCheckIn: "Awaiting check-in",
    theServerChecksTheClassRosterValidTimeAndPermittedLocation:
      "The server checks the class roster, valid time, and permitted location.",
    confirmTheClassDetailsBeforeCheckingIn:
      "Confirm the class details before checking in",
    yourCurrentLocationWillBeObtainedOnceForThisCheckIn:
      "Your current location will be obtained once for this check-in",
    courseAttendanceRecords: "Course attendance records",
    attendanceRatesAreGroupedByCourseAndIncludeOnlyRecordsSubmittedByTeachers:
      "Attendance rates are grouped by course and include only records submitted by teachers",
    courseAttendanceRate: "Course attendance rate",
    attendanceSessions: "Attendance sessions",
    exempt: "Exempt",
    noNotesForThisAttendanceSession: "No notes for this attendance session",
    appeal: "Appeal",
    noSubmittedCourseAttendanceRecords:
      "No submitted course attendance records",
    attendanceAppeal: "Attendance appeal",
    appealReason: "Appeal reason",
    explainWhyYouAreDisputingThisAttendanceRecord:
      "Explain why you are disputing this attendance record",
    submitAppeal: "Submit appeal",
    theCheckInCodeIsInvalidOrYouAreNotOnTheClassRoster:
      "The check-in code is invalid or you are not on the class roster.",
    thisIsNotAValidClassroomCheckInQRCode:
      "This is not a valid classroom check-in QR code.",
    unableToStartScanningAllowCameraAccessForTheAppInSystemSettings:
      "Unable to start scanning. Allow camera access for the app in system settings.",
    enterAReasonForTheAppeal: "Enter a reason for the appeal",
    appealSubmitted: "Appeal submitted",
    takeAttendanceAndMonitorEachStudentSAttendanceInThisCourse:
      "Take attendance and monitor each student’s attendance in this course.",
    courseTaskNumberOrTeachingClass: "Course, task number, or teaching class",
    administrativeClassMajorOrClassCode:
      "Administrative class, major, or class code",
    attendanceRecords: "Attendance records",
    courseStatistics: "Course statistics",
    noTeachingClassesAreAvailableForAttendance:
      "No teaching classes are available for attendance",
    newAttendanceSheet: "New attendance sheet",
    attendanceSheetNameOrNotes: "Attendance sheet name or notes",
    submitted: "Submitted",
    teacherRollCall: "Teacher roll call",
    locationCheckIn: "Location check-in",
    noAttendanceSheetsYetUseTheButtonAboveToCreateOne:
      "No attendance sheets yet. Use the button above to create one.",
    showCheckInCode: "Show check-in code",
    endEarly: "End early",
    importExcel: "Import Excel",
    setInBulk: "Set in bulk:",
    markAllPresent: "Mark all present",
    markAllAbsent: "Mark all absent",
    markAllLate: "Mark all late",
    selfCheckIn: "Self check-in",
    notCheckedIn: "Not checked in",
    selectATeachingClassToViewStatistics:
      "Select a teaching class to view statistics",
    courseAttendanceRecord: "Course attendance record",
    exportStatisticsToExcel: "Export statistics to Excel",
    overallCourseAttendanceRate: "Overall course attendance rate",
    presentAndLateBothCountAsAttendance:
      "Present and late both count as attendance",
    students: "Students",
    submittedSessions: "Submitted sessions",
    studentsWithPerfectAttendance: "Students with perfect attendance",
    studentsAbsentOrLate: "Students absent or late",
    attendanceStatusDistribution: "Attendance status distribution",
    onlySubmittedSessionsAreCountedExemptStudentsAreExcludedFromRequiredAttendanceLeaveCountsAsRequiredButNotAttended:
      "Only submitted sessions are counted. Exempt students are excluded from required attendance; leave counts as required but not attended.",
    locationPermissionWasDeniedAllowPreciseLocationAccessForTheAppInSystemSettings:
      "Location permission was denied. Allow precise location access for the app in system settings.",
    locationRequestTimedOutMoveToALocationWithABetterSignalAndTryAgain:
      "Location request timed out. Move to a location with a better signal and try again.",
    teacherPhoneLocationObtained: "Teacher phone location obtained",
    enterAnAttendanceSheetName: "Enter an attendance sheet name.",
    attendanceRecordsSaved: "Attendance records saved",
    attendanceSheetSubmitted: "Attendance sheet submitted",
    attendanceSheetDeleted: "Attendance sheet deleted",
    personalTeachingCalendarSubscription:
      "Personal teaching calendar subscription",
    liveChanges: "Live changes",
    subscriptionEnabled: "Subscription enabled",
    calendarClientsUpdateTimetableExamAndLabChangesAtTheNextSync:
      "Calendar clients update timetable, exam, and lab changes at the next sync.",
    subscriptionURL: "Subscription URL",
    copySubscriptionURL: "Copy subscription URL",
    thisURLActsAsAnAccessKeyDoNotShareItPublicly:
      "This URL acts as an access key. Do not share it publicly.",
    subscribeInACalendarApp: "Subscribe in a calendar app",
    downloadOneTimeICS: "Download one-time ICS",
    resetURL: "Reset URL",
    disableSubscription: "Disable subscription",
    personalCalendar: "Personal calendar",
    syncTeachingSchedulesToYourCalendar:
      "Sync teaching schedules to your calendar",
    enablingCreatesAPersonalSubscriptionURLThatCanBeResetOrDisabledAtAnyTime:
      "Enabling creates a personal subscription URL that can be reset or disabled at any time.",
    enablePersonalCalendarSubscription: "Enable personal calendar subscription",
    downloadOneTimeICSOnly: "Download one-time ICS only",
    automaticallySynchronized: "Automatically synchronized",
    publishedRegularClassesAndTheLatestAdjustments:
      "Published regular classes and the latest adjustments",
    studentExamsAndMakeupExamsTeacherClassesAndInvigilation:
      "Student exams and makeup exams; teacher classes and invigilation",
    centralizedLabsAndTheStudentSBookedSelfScheduledLabs:
      "Centralized labs and the student’s booked self-scheduled labs",
    flexibleCoursesGenerateAnAllDayReminderOnTheFirstDayOfTerm:
      "Flexible courses generate an all-day reminder on the first day of term",
    personalTeachingCalendarSubscriptionEnabled:
      "Personal teaching calendar subscription enabled",
    subscriptionURLReset: "Subscription URL reset",
    personalTeachingCalendarSubscriptionDisabled:
      "Personal teaching calendar subscription disabled",
    subscriptionURLCopied: "Subscription URL copied",
    copyFailedSelectTheSubscriptionURLManually:
      "Copy failed. Select the subscription URL manually.",
    selectATerm: "Select a term",
    selectTimetableVersion: "Select timetable version",
    classTimetable: "Class timetable",
    teacherTimetable: "Teacher timetable",
    venueTimetable: "Venue timetable",
    selectTeacher: "Select teacher",
    allTeachingBuildings: "All teaching buildings",
    batchExport: "Batch export",
    selectUpTo100ItemsFromTheCurrentResults:
      "Select up to 100 items from the current results",
    selectTimetablesToExport: "Select timetables to export",
    selectAllFilteredResults: "Select all filtered results",
    clear: "Clear",
    overview: "Overview",
    weekView: "Week view",
    dayView: "Day view",
    previousWeek: "Previous week",
    selectTeachingWeek: "Select teaching week",
    nextWeek: "Next week",
    goToCurrentWeek: "Go to current week",
    subscribeToCalendar: "Subscribe to calendar",
    exportPDF: "Export PDF",
    thisTermSTimetableHasNotBeenPublished:
      "This term’s timetable has not been published",
    flexibleCourses: "Flexible courses",
    doesNotOccupyRegularClassTimeOrRooms:
      "Does not occupy regular class time or rooms",
    fullTermOverview: "Full term overview",
    regularClassesAreShownByPeriodFollowedByExamsAndLabsByDate:
      "Regular classes are shown by period, followed by exams and labs by date",
    courseCardsShowTheWeekRangeAndOddEvenWeekPattern:
      "Course cards show the week range and odd/even week pattern",
    noClassesExamsOrLabsThisWeek: "No classes, exams, or labs this week",
    period: "Period",
    lab: "Lab",
    labClass: "Lab class",
    teacherToBeDetermined: "Teacher to be determined",
    noTeachingActivitiesOnThisDay: "No teaching activities on this day",
    publishedExamSchedule: "Published exam schedule",
    labSchedule: "Lab schedule",
    myLabSchedule: "My lab schedule",
  },
  calendar: {
    title: "Academic calendar",
    description:
      "Teaching dates, public holidays, and upcoming reminders share one calendar. These reminders do not change any business rules or deadlines.",
    add: "Add event",
    currentTerm: "Current term",
    today: "Today",
    previousMonth: "Previous month",
    nextMonth: "Next month",
    teachingSchedule: "Teaching event",
    due: "Due soon",
    info: "Calendar reminders are informational. They are not tasks and do not restrict any workflow.",
    monthAgenda: "This month",
    items: "{count} items",
    audience: "Audience: {audience}",
    dueReminder: "Due soon",
    edit: "Edit",
    delete: "Delete",
    empty: "No events this month",
    allRoles: "All roles",
    examTitle: "Exam: {course}",
    cancel: "Cancel",
    save: "Save",
    kinds: {
      course: "Course selection",
      grade: "Grades",
      evaluation: "Evaluation",
      exam: "Exam",
      graduation: "Graduation audit",
      holiday: "Public holiday",
      other: "Other",
    },
    roles: {
      SuperAdmin: "Super administrator",
      AcademicAdmin: "Academic administrator",
      CollegeAdmin: "College administrator",
      Leader: "Leader",
      Counselor: "Counselor",
      Teacher: "Teacher",
      Student: "Student",
      MaintenanceAdmin: "Maintenance administrator",
      MaintenanceStaff: "Maintenance staff",
      PhysicalEducationAdmin: "Physical education administrator",
      DormitoryAdmin: "Dormitory administrator",
      StudentAffairsAdmin: "Student affairs administrator",
    },
    dialog: { edit: "Edit calendar event", add: "Add calendar event" },
    form: {
      term: "Term",
      name: "Event name",
      type: "Event type",
      range: "Start / end",
      to: "to",
      reminder: "Advance reminder",
      reminderHint: "days (controls due-soon highlighting only)",
      roles: "Audience roles",
      rolesHint: "Leave empty to show the event to all roles.",
      description: "Description",
      enabled: "Enabled",
    },
    messages: {
      selectTerm: "Select the term that will receive the holiday events.",
      syncConfirm:
        "Sync public holidays for {year} and replace previously synced data for that year in this term?",
      synced:
        "Synced {count} holiday or adjusted-workday events covering {days} days.",
      required: "Enter a term, event name, and start date.",
      saved: "Calendar event saved. It is used only for display and reminders.",
      deleteConfirm: "Delete “{title}”?",
      deleteTitle: "Delete event",
      deleted: "Event deleted",
    },
    sync: {
      title: "Sync public holidays",
      action: "Sync public holidays",
      confirm: "Sync",
      intro:
        "Read the selected year from the holiday data source and add it to the current term. Syncing the same year again replaces previously synced data.",
      preview: "Preview data",
      previewHint: "Select Preview to load holiday data",
      dayOff: "Day off",
      workday: "Adjusted workday",
      submit: "Sync to current term",
    },
  },
};
