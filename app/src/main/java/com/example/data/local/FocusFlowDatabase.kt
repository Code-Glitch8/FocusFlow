package com.example.data.local

import android.content.Context
import androidx.room.Database
import androidx.room.Room
import androidx.room.RoomDatabase
import androidx.room.TypeConverters
import androidx.room.migration.Migration
import androidx.sqlite.db.SupportSQLiteDatabase

@Database(
    entities = [
        SubjectEntity::class,
        ChapterEntity::class,
        StudyTaskEntity::class,
        SubtaskEntity::class,
        FocusSessionEntity::class,
        SessionChapterEntity::class,
        SessionTaskEntity::class,
        PresetEntity::class,
        PresetChapterEntity::class,
        PresetTaskEntity::class,
        BlockedAppEntity::class,
        AllowedAppEntity::class,
        BreakConfigEntity::class,
        SessionSummaryEntity::class,
        DashboardWidgetEntity::class,
        CustomCatalogAppEntity::class,
        StudyGoalEntity::class,
        CalendarEventEntity::class,
        RecurringClassEntity::class
    ],
    version = 3,
    exportSchema = false
)
@TypeConverters(FocusFlowConverters::class)
abstract class FocusFlowDatabase : RoomDatabase() {
    abstract fun dao(): FocusFlowDao

    companion object {
        @Volatile
        private var INSTANCE: FocusFlowDatabase? = null

        val MIGRATION_2_3 = object : Migration(2, 3) {
            override fun migrate(db: SupportSQLiteDatabase) {
                db.execSQL(
                    """
                    CREATE TABLE IF NOT EXISTS study_tasks_new (
                        id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
                        title TEXT NOT NULL,
                        subjectId INTEGER,
                        chapterId INTEGER,
                        estimatedMinutes INTEGER,
                        scheduledDateKey TEXT NOT NULL DEFAULT '',
                        carryoverDismissed INTEGER NOT NULL DEFAULT 0,
                        status TEXT NOT NULL,
                        origin TEXT NOT NULL,
                        createdAt INTEGER NOT NULL,
                        completedAt INTEGER
                    )
                    """.trimIndent()
                )
                db.execSQL(
                    """
                    INSERT INTO study_tasks_new (
                        id, title, subjectId, chapterId, estimatedMinutes,
                        scheduledDateKey, carryoverDismissed, status, origin, createdAt, completedAt
                    )
                    SELECT id, title, subjectId, chapterId, estimatedMinutes,
                           '', 0, status, origin, createdAt, completedAt
                    FROM study_tasks
                    """.trimIndent()
                )
                db.execSQL("DROP TABLE study_tasks")
                db.execSQL("ALTER TABLE study_tasks_new RENAME TO study_tasks")
            }
        }

        fun getInstance(context: Context): FocusFlowDatabase {
            return INSTANCE ?: synchronized(this) {
                INSTANCE ?: Room.databaseBuilder(
                    context.applicationContext,
                    FocusFlowDatabase::class.java,
                    "focusflow_room.db"
                )
                    .addMigrations(MIGRATION_2_3)
                    .fallbackToDestructiveMigration(dropAllTables = true)
                    .build()
                    .also { INSTANCE = it }
            }
        }
    }
}
