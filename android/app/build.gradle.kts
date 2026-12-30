plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
}

val signingVariables = listOf(
    "ANDROID_KEYSTORE_PATH",
    "ANDROID_KEYSTORE_PASSWORD",
    "ANDROID_KEY_ALIAS",
    "ANDROID_KEY_PASSWORD",
)
val signing = signingVariables.associateWith { providers.environmentVariable(it).orNull.orEmpty() }
val missingSigningVariables = signing.filterValues { it.isEmpty() }.keys.toList()

android {
    namespace = "fr.ajustor.winlock"
    compileSdk {
        version = release(37)
    }

    defaultConfig {
        applicationId = "fr.ajustor.winlock"
        minSdk = 31
        targetSdk = 37
        versionName = providers.gradleProperty("winlock.versionName").get()
        versionCode = providers.gradleProperty("winlock.versionCode").get().toInt()
    }

    signingConfigs {
        if (missingSigningVariables.isEmpty()) {
            create("release") {
                storeFile = file(signing.getValue("ANDROID_KEYSTORE_PATH"))
                storePassword = signing.getValue("ANDROID_KEYSTORE_PASSWORD")
                keyAlias = signing.getValue("ANDROID_KEY_ALIAS")
                keyPassword = signing.getValue("ANDROID_KEY_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.findByName("release")
        }
    }

    androidResources {
        // The app is only in French. Without this, it carries its libraries in more than 80 languages.
        localeFilters += "fr"
    }

    packaging {
        dex {
            // Compressed: the APK is what users download. Android keeps an extracted copy, about 2 MB.
            useLegacyPackaging = true
        }
    }

    buildFeatures {
        compose = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    lint {
        warningsAsErrors = true
        // Newer versions are published all the time: they must not break an unchanged build.
        disable += listOf("GradleDependency", "NewerVersionAvailable", "AndroidGradlePluginVersion", "OldTargetApi")
    }
}

kotlin {
    compilerOptions {
        allWarningsAsErrors = true
    }
}

// Without this, Gradle would produce an unsigned APK and call it a success.
val checkReleaseSigning = tasks.register("checkReleaseSigning") {
    val missing = missingSigningVariables
    doLast {
        if (missing.isNotEmpty()) {
            throw GradleException("Release signing is not configured. Missing environment variables: ${missing.joinToString()}.")
        }
    }
}
tasks.matching { it.name == "preReleaseBuild" }.configureEach { dependsOn(checkReleaseSigning) }

tasks.withType<Test>().configureEach {
    val vectors = rootProject.layout.projectDirectory.file("../docs/test-vectors.json").asFile
    inputs.file(vectors).withPropertyName("testVectors").withPathSensitivity(PathSensitivity.NONE)
    systemProperty("winlock.testVectors", vectors.path)
}

dependencies {
    implementation(platform(libs.compose.bom))
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.biometric)
    implementation(libs.androidx.core)
    implementation(libs.androidx.fragment)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(libs.compose.foundation)
    implementation(libs.compose.material3)
    implementation(libs.compose.ui)
    implementation(libs.coroutines.android)

    testImplementation(libs.coroutines.test)
    testImplementation(libs.junit)
}
