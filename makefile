ARCH?=$(shell uname -m | sed -e s/i.86/x86/ -e s/x86_64/x64/)
CONFIGURATION ?= ReleaseLinux
# GStreamer playback needs the glue library. make builds it only if the GStreamer development files are installed.
GSTREAMER_PKGS = gstreamer-1.0 gstreamer-base-1.0 gstreamer-controller-1.0
all:
	$(MAKE) -C PitchTracker
	@if pkg-config --exists $(GSTREAMER_PKGS); then \
		$(MAKE) -C GstreamerSharpGlue; \
	else \
		echo "GStreamer development files not found. The glue library for GStreamer playback is not built."; \
	fi
	dotnet build Vocaluxe/Vocaluxe.csproj -p:Platform=$(ARCH) -c $(CONFIGURATION)
	for project in PartyModes/*/*.csproj; do dotnet build $$project -c $(CONFIGURATION) || exit 1; done

clean:
	dotnet clean Vocaluxe/Vocaluxe.csproj -p:Platform=$(ARCH) -c $(CONFIGURATION)
	$(MAKE) -C PitchTracker clean
	$(MAKE) -C GstreamerSharpGlue clean

.PHONY: all clean install install_icon run test
run:
	./vocaluxe

test: all
	dotnet test Tests/Tests.csproj -p:Platform=$(ARCH) -c $(CONFIGURATION)

INSTALLPATH?=/usr/share/vocaluxe
WRONG_ARCH=$(shell echo $(ARCH) | sed -e s/x86/x64/ -e s/x64/x86/)
install:
	mkdir -p $(DESTDIR)$(INSTALLPATH)
	cp -ru Output/. $(DESTDIR)$(INSTALLPATH)
	rm -rf $(DESTDIR)$(INSTALLPATH)/$(WRONG_ARCH)

ICONPATH?=/usr/share/applications
install_icon:
	mkdir -p $(DESTDIR)$(ICONPATH)
	cp Vocaluxe/Linux/Package/Vocaluxe.desktop $(DESTDIR)$(ICONPATH)/
	sed -i -e 's=INSTALLPATH=$(INSTALLPATH)=' $(DESTDIR)$(ICONPATH)/Vocaluxe.desktop

